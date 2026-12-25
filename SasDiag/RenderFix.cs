using System.Globalization;
using System.Reflection;

namespace SasDiag;

// Issue #15: минимальная коррекция потери насыщенности на Android.
// Оригинальный BloomCombine для слоя Outside использует BaseSaturation = 0.4
// (LayerTintCatalog.layerTintData[0].sat), из-за чего насыщенность финального
// кадра падает с ~0.019 до ~0.005. Поднимаем параметр до 0.8 только для слоя 0.
// Правка выполняется в памяти после инициализации LayerTintCatalog; salt.exe не меняется.
static class RenderFix
{
    const float OutsideBaseSaturation = 0.8f;
    const BindingFlags Stat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    const BindingFlags Inst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    static Type tCatalog;
    static FieldInfo fData;
    static Type tTint;
    static FieldInfo fSat;
    static object appliedArr;
    static bool failed;

    public static void Tick(Android.Content.Context ctx)
    {
        if (failed) return;
        try
        {
            if (tCatalog == null)
            {
                tCatalog = GameBridge.FindGameType("ProjectTower.map.layertint.LayerTintCatalog")
                    ?? GameBridge.FindSimpleType("LayerTintCatalog");
                if (tCatalog == null) return;
                fData = tCatalog.GetField("layerTintData", Stat);
                if (fData == null) { failed = true; return; }
                tTint = GameBridge.FindGameType("ProjectTower.map.layertint.LayerTintCatalog+LayerTintData")
                    ?? fData.FieldType.GetElementType();
                fSat = tTint?.GetField("sat", Inst);
                if (fSat == null) { failed = true; return; }
            }
            var arr = fData.GetValue(null) as Array;
            if (arr == null || arr.Length == 0) return;
            if (ReferenceEquals(arr, appliedArr)) return;

            var item = arr.GetValue(0);
            if (item == null) return;
            float before = Convert.ToSingle(fSat.GetValue(item), CultureInfo.InvariantCulture);
            if (Math.Abs(before - OutsideBaseSaturation) < 0.0001f)
            {
                appliedArr = arr;
                return;
            }
            fSat.SetValue(item, OutsideBaseSaturation);
            arr.SetValue(item, 0);
            float after = Convert.ToSingle(fSat.GetValue(arr.GetValue(0)), CultureInfo.InvariantCulture);
            Report.Add(ctx, "[bgfix] LayerTintCatalog.layerTintData[0].sat: "
                + before.ToString("0.###", CultureInfo.InvariantCulture) + " -> "
                + after.ToString("0.###", CultureInfo.InvariantCulture)
                + " (BloomCombine BaseSaturation, memory only)");
            appliedArr = arr;
        }
        catch (Exception e)
        {
            failed = true;
            try { Report.Add(ctx, "[bgfix] ошибка: " + e.GetType().Name + ": " + e.Message); } catch { }
        }
    }
}
