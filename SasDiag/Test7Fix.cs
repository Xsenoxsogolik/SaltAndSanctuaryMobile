using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SasDiag;

// Test 7 (issue #7): SimpleDrawGame передаёт effect=null в Map.Draw / MapMgr.DrawFore,
// а Map.Draw при наличии отложенных сегментов (cell.flags 20/32/91, totalNoParchmentSegs>0)
// вызывает LayerTintCatalog.SetBloomTint(null, ...) и падает NRE на Parameters["r"].
// Патчим В ПАМЯТИ (не на диске) начало Map.Draw:
//   if (effect == null) effect = GameDraw.detailBloomTintEffect;
// Ненулевые Effect не затрагиваются; файл salt.exe остаётся неизменным.
static class Test7Fix
{
    public static byte[] PatchAssembly(byte[] original, Action<string> log)
    {
        try
        {
            using var ms = new MemoryStream(original);
            var asm = AssemblyDefinition.ReadAssembly(ms, new ReaderParameters { InMemory = true, ReadSymbols = false });
            var module = asm.MainModule;
            var mapType = module.GetType("MapEdit.map.Map");
            if (mapType == null)
            {
                log("[test7] IL patch: тип MapEdit.map.Map не найден");
                return original;
            }
            var draw = mapType.Methods.FirstOrDefault(m => m.Name == "Draw"
                && m.HasParameters && m.Parameters.Count == 6
                && m.Parameters[0].ParameterType.FullName == "System.Int32"
                && m.Parameters[3].ParameterType.FullName == "Microsoft.Xna.Framework.Graphics.Effect");
            if (draw == null || !draw.HasBody)
            {
                log("[test7] IL patch: Map.Draw(int,int,GlowMgr,Effect,float,Player) не найден");
                return original;
            }
            var gdType = module.GetType("ProjectTower.game.GameDraw");
            var field = gdType?.Fields.FirstOrDefault(f => f.Name == "detailBloomTintEffect");
            if (field == null)
            {
                log("[test7] IL patch: GameDraw.detailBloomTintEffect не найдено");
                return original;
            }
            var effectParam = draw.Parameters[3];
            var body = draw.Body;
            var first = body.Instructions[0];
            var proc = body.GetILProcessor();
            var ldarg = Instruction.Create(OpCodes.Ldarg, effectParam);
            var brtrue = Instruction.Create(OpCodes.Brtrue, first);
            var ldsfld = Instruction.Create(OpCodes.Ldsfld, field);
            var starg = Instruction.Create(OpCodes.Starg, effectParam);
            // Вставляем перед первой исходной инструкцией:
            //   ldarg effect; brtrue first; ldsfld detail; starg effect; first: ...
            proc.InsertBefore(first, ldarg);
            proc.InsertBefore(first, brtrue);
            proc.InsertBefore(first, ldsfld);
            proc.InsertBefore(first, starg);

            using var outMs = new MemoryStream();
            asm.Write(outMs);
            var patched = outMs.ToArray();
            log("[test7] IL patch Map.Draw entry: ok (effect==null -> GameDraw.detailBloomTintEffect), bytes " + original.Length + " -> " + patched.Length);
            return patched;
        }
        catch (Exception e)
        {
            log("[test7] IL patch FAILED: " + e.GetType().Name + ": " + e.Message + "; загружаю оригинальный salt.exe");
            return original;
        }
    }
}
