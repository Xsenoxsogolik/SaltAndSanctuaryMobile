using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SasDiag;

// Issue #14: MonoGame SoundEffectInstancePool has a hard cap of 32 playing instances.
// Sound.Play3DSound / PlayCategory / Play3DVox create SoundEffectInstance and call Play()
// without protection; a 33rd simultaneous sound throws InstancePlayLimitException and
// kills the game in the update loop (confirmed by Realme Neo8 report: HitGore -> Play3DSound).
// Patch all SoundEffectInstance.Play call sites in the in-memory assembly to a guard that
// catches ONLY InstancePlayLimitException and drops the sound when the pool is full.
// Game mechanics, sound bank, cue bank and playback when a voice is free are unchanged.
static class AudioFix
{
    public static byte[] PatchAssembly(byte[] original, Action<string> log)
    {
        try
        {
            using var ms = new MemoryStream(original);
            var asm = AssemblyDefinition.ReadAssembly(ms, new ReaderParameters { InMemory = true, ReadSymbols = false });
            var module = asm.MainModule;
            var monoRef = module.AssemblyReferences.FirstOrDefault(a => string.Equals(a.Name, "MonoGame.Framework", StringComparison.Ordinal));
            if (monoRef == null)
            {
                log("[audio] IL patch: reference MonoGame.Framework not found");
                return original;
            }

            var soundEffectInstanceType = new TypeReference("Microsoft.Xna.Framework.Audio", "SoundEffectInstance", module, monoRef);
            var playLimitType = new TypeReference("Microsoft.Xna.Framework.Audio", "InstancePlayLimitException", module, monoRef);
            var playRef = new MethodReference("Play", module.TypeSystem.Void, soundEffectInstanceType) { HasThis = true };

            var callSites = new List<(MethodDefinition method, Instruction instr)>();
            foreach (var type in AllTypes(module.Types))
            {
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody) continue;
                    foreach (var ins in method.Body.Instructions)
                    {
                        if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call)
                            && ins.Operand is MethodReference mr
                            && mr.Name == "Play"
                            && mr.Parameters.Count == 0
                            && mr.DeclaringType.FullName == "Microsoft.Xna.Framework.Audio.SoundEffectInstance")
                        {
                            callSites.Add((method, ins));
                        }
                    }
                }
            }
            if (callSites.Count == 0)
            {
                log("[audio] IL patch: SoundEffectInstance.Play calls not found");
                return original;
            }

            var guardType = new TypeDefinition(
                "ProjectTower.audio", "SasSoundGuard",
                TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
                module.TypeSystem.Object);
            module.Types.Add(guardType);

            var droppedField = new FieldDefinition("DroppedCount", FieldAttributes.Public | FieldAttributes.Static, module.TypeSystem.Int32);
            guardType.Fields.Add(droppedField);

            var playGuard = new MethodDefinition("Play",
                MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
                module.TypeSystem.Void);
            playGuard.Parameters.Add(new ParameterDefinition("instance", ParameterAttributes.None, soundEffectInstanceType));
            guardType.Methods.Add(playGuard);

            var il = playGuard.Body.GetILProcessor();
            var ret = Instruction.Create(OpCodes.Ret);
            var ldarg0 = Instruction.Create(OpCodes.Ldarg_0);
            var brfalseRet = Instruction.Create(OpCodes.Brfalse, ret);
            var tryStart = Instruction.Create(OpCodes.Ldarg_0);
            var callPlay = Instruction.Create(OpCodes.Callvirt, playRef);
            var leaveTry = Instruction.Create(OpCodes.Leave, ret);
            var handlerStart = Instruction.Create(OpCodes.Pop);
            var loadDropped = Instruction.Create(OpCodes.Ldsfld, droppedField);
            var loadOne = Instruction.Create(OpCodes.Ldc_I4_1);
            var addOne = Instruction.Create(OpCodes.Add);
            var storeDropped = Instruction.Create(OpCodes.Stsfld, droppedField);
            var leaveHandler = Instruction.Create(OpCodes.Leave, ret);

            il.Append(ldarg0);
            il.Append(brfalseRet);
            il.Append(tryStart);
            il.Append(callPlay);
            il.Append(leaveTry);
            il.Append(handlerStart);
            il.Append(loadDropped);
            il.Append(loadOne);
            il.Append(addOne);
            il.Append(storeDropped);
            il.Append(leaveHandler);
            il.Append(ret);

            playGuard.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
            {
                CatchType = playLimitType,
                TryStart = tryStart,
                TryEnd = handlerStart,
                HandlerStart = handlerStart,
                HandlerEnd = ret
            });

            var guardRef = new MethodReference("Play", module.TypeSystem.Void, guardType) { HasThis = false };
            guardRef.Parameters.Add(new ParameterDefinition("instance", ParameterAttributes.None, soundEffectInstanceType));
            foreach (var (_, ins) in callSites)
            {
                ins.OpCode = OpCodes.Call;
                ins.Operand = guardRef;
            }

            using var outMs = new MemoryStream();
            asm.Write(outMs);
            var patched = outMs.ToArray();
            log("[audio] IL patch SoundEffectInstance.Play guarded=" + callSites.Count + ", guard=ProjectTower.audio.SasSoundGuard, bytes " + original.Length + " -> " + patched.Length);
            return patched;
        }
        catch (Exception e)
        {
            log("[audio] IL patch FAILED: " + e.GetType().Name + ": " + e.Message + "; loading original salt.exe");
            return original;
        }
    }

    static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types)
    {
        foreach (var t in types)
        {
            yield return t;
            foreach (var n in AllTypes(t.NestedTypes)) yield return n;
        }
    }
}
