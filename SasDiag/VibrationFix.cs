using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SasDiag;

// Issue #24: MonoGame Android GamePad.PlatformSetVibration игнорирует значения моторов
// и на каждый вызов делает Vibrate(500ms). Игра (Player.UpdateVibration) вызывает
// GamePad.SetVibration каждый кадр, даже при ConfigMgr.vibration == 0 (передаёт 0,0),
// поэтому DualShock 4 вибрирует бесконечно при отключённой вибрации.
// Патчим в памяти salt.exe: все вызовы GamePad.SetVibration(PlayerIndex, float, float)
// идут через guard, который вызывает оригинал только если хотя бы один мотор > 0.
static class VibrationFix
{
    public static byte[] PatchAssembly(byte[] original, Action<string> log)
    {
        try
        {
            using var ms = new MemoryStream(original);
            var asm = AssemblyDefinition.ReadAssembly(ms, new ReaderParameters { InMemory = true, ReadSymbols = false });
            var module = asm.MainModule;

            var callSites = new List<Instruction>();
            MethodReference setVibRef = null;
            foreach (var type in AllTypes(module.Types))
            {
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody) continue;
                    foreach (var ins in method.Body.Instructions)
                    {
                        if ((ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
                            && ins.Operand is MethodReference mr
                            && mr.Name == "SetVibration"
                            && mr.DeclaringType?.FullName == "Microsoft.Xna.Framework.Input.GamePad"
                            && mr.Parameters.Count == 3
                            && mr.Parameters[0].ParameterType.FullName == "Microsoft.Xna.Framework.PlayerIndex")
                        {
                            callSites.Add(ins);
                            setVibRef ??= mr;
                        }
                    }
                }
            }
            if (callSites.Count == 0 || setVibRef == null)
            {
                log("[vib] IL patch: GamePad.SetVibration(PlayerIndex,float,float) calls not found");
                return original;
            }

            var guardType = new TypeDefinition(
                "ProjectTower.audio", "SasVibrationGuard",
                TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
                module.TypeSystem.Object);
            module.Types.Add(guardType);

            var guard = new MethodDefinition("SetVibration",
                MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
                module.TypeSystem.Boolean);
            guard.Parameters.Add(new ParameterDefinition("playerIndex", ParameterAttributes.None, setVibRef.Parameters[0].ParameterType));
            guard.Parameters.Add(new ParameterDefinition("leftMotor", ParameterAttributes.None, module.TypeSystem.Single));
            guard.Parameters.Add(new ParameterDefinition("rightMotor", ParameterAttributes.None, module.TypeSystem.Single));
            guardType.Methods.Add(guard);

            var il = guard.Body.GetILProcessor();
            var doCall = Instruction.Create(OpCodes.Ldarg_0);
            var falseRet = Instruction.Create(OpCodes.Ldc_I4_0);
            var ret = Instruction.Create(OpCodes.Ret);
            il.Append(Instruction.Create(OpCodes.Ldarg_1));
            il.Append(Instruction.Create(OpCodes.Ldc_R4, 0f));
            il.Append(Instruction.Create(OpCodes.Bgt, doCall));
            il.Append(Instruction.Create(OpCodes.Ldarg_2));
            il.Append(Instruction.Create(OpCodes.Ldc_R4, 0f));
            il.Append(Instruction.Create(OpCodes.Ble, falseRet));
            il.Append(doCall);
            il.Append(Instruction.Create(OpCodes.Ldarg_1));
            il.Append(Instruction.Create(OpCodes.Ldarg_2));
            il.Append(Instruction.Create(OpCodes.Call, setVibRef));
            il.Append(ret);
            il.Append(falseRet);
            il.Append(ret);

            var guardRef = new MethodReference("SetVibration", module.TypeSystem.Boolean, guardType) { HasThis = false };
            guardRef.Parameters.Add(new ParameterDefinition("playerIndex", ParameterAttributes.None, setVibRef.Parameters[0].ParameterType));
            guardRef.Parameters.Add(new ParameterDefinition("leftMotor", ParameterAttributes.None, module.TypeSystem.Single));
            guardRef.Parameters.Add(new ParameterDefinition("rightMotor", ParameterAttributes.None, module.TypeSystem.Single));
            foreach (var ins in callSites)
            {
                ins.OpCode = OpCodes.Call;
                ins.Operand = guardRef;
            }

            using var outMs = new MemoryStream();
            asm.Write(outMs);
            var patched = outMs.ToArray();
            log("[vib] IL patch GamePad.SetVibration guarded=" + callSites.Count + ", guard=ProjectTower.audio.SasVibrationGuard, bytes " + original.Length + " -> " + patched.Length);
            return patched;
        }
        catch (Exception e)
        {
            log("[vib] IL patch FAILED: " + e.GetType().Name + ": " + e.Message + "; загружаю оригинальный salt.exe");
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
