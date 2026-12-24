using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;

namespace SasDiag;

// Мост к оригинальной игре (salt.exe): читает состояние и вызывает её собственные методы
// через рефлексию. Никаких параллельных реализаций взаимодействий: действия выполняет
// оригинальный CharCols.CheckInteraction / PlayerDialog / DialogMenuLevel.
static class GameBridge
{
    const BindingFlags Inst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags Stat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    public static bool Ready { get; private set; }

    static Assembly asm;
    static Type tPlayerMgr, tCharMgr, tCharCols, tLoc, tLootCat;
    static MethodInfo mGetMainPlayer, mGetPlayerChar, mCheckInteraction, mGetLocStr;

    public static void Init()
    {
        if (Ready) return;
        try
        {
            Assembly found = null;
            foreach (var a in AssemblyLoadContext.Default.Assemblies)
            {
                if (a.GetType("ProjectTower.player.PlayerMgr", false) != null) { found = a; break; }
            }
            if (found == null) return;
            asm = found;
            tPlayerMgr = asm.GetType("ProjectTower.player.PlayerMgr", false);
            tCharMgr = asm.GetType("ProjectTower.character.CharMgr", false);
            tCharCols = asm.GetType("ProjectTower.character.CharCols", false);
            tLoc = asm.GetType("DialogEdit.LocStrings", false);
            tLootCat = asm.GetType("LootEdit.loot.LootCatalog", false) ?? FindSimple("LootCatalog");
            mGetMainPlayer = tPlayerMgr?.GetMethod("GetMainPlayer", Stat, null, Type.EmptyTypes, null);
            mGetPlayerChar = tCharMgr?.GetMethods(Stat).FirstOrDefault(x => x.Name == "GetPlayerCharacter" && x.GetParameters().Length == 1);
            mCheckInteraction = tCharCols?.GetMethods(Stat).FirstOrDefault(x => x.Name == "CheckInteraction" && x.GetParameters().Length == 1);
            mGetLocStr = tLoc?.GetMethod("GetLocStr", Stat, null, new[] { typeof(int) }, null);
            Ready = mGetMainPlayer != null && mGetPlayerChar != null && mCheckInteraction != null;
        }
        catch { Ready = false; }
    }

    public static Type FindGameType(string fullName)
    {
        try { Init(); return asm?.GetType(fullName, false); } catch { return null; }
    }

    static Type FindSimple(string name)
    {
        try
        {
            foreach (var x in asm.GetTypes()) if (x.Name == name) return x;
        }
        catch { }
        return null;
    }

    public static Type FindSimpleType(string name) => FindSimple(name);

    public static FieldInfo FindField(Type t, string name)
    {
        for (var cur = t; cur != null; cur = cur.BaseType)
        {
            var f = cur.GetField(name, Inst | Stat | BindingFlags.DeclaredOnly);
            if (f != null) return f;
        }
        return null;
    }

    public static object Get(object o, string name)
    {
        if (o == null) return null;
        try { return FindField(o.GetType(), name)?.GetValue(o); } catch { return null; }
    }

    public static void Set(object o, string name, object v)
    {
        if (o == null) return;
        try { FindField(o.GetType(), name)?.SetValue(o, v); } catch { }
    }

    public static object Static(Type t, string name)
    {
        try { return t?.GetField(name, Stat)?.GetValue(null); } catch { return null; }
    }

    public static object MainPlayer()
    {
        Init();
        if (!Ready) return null;
        try { return mGetMainPlayer.Invoke(null, null); } catch { return null; }
    }

    public static object PlayerCharacter(object player)
    {
        try { return player == null ? null : mGetPlayerChar.Invoke(null, new[] { player }); } catch { return null; }
    }

    // Оригинальное действие «использовать/взаимодействовать» — ровно то, что вызывает игра
    // при нажатии клавиши Use (CharCols.CheckInteraction(character)).
    public static bool FireInteraction()
    {
        var p = MainPlayer();
        var c = PlayerCharacter(p);
        if (c == null) return false;
        try
        {
            mCheckInteraction.Invoke(null, new[] { c });
            return true;
        }
        catch (Exception e) { LastError = e.InnerException?.Message ?? e.Message; return false; }
    }

    public static string LastError;

    public static int GameState()
    {
        try
        {
            var gm = asm?.GetType("ProjectTower.gamestate.GameStateManager", false);
            var v = gm?.GetField("gameState", Stat)?.GetValue(null);
            return v is int i ? i : -1;
        }
        catch { return -1; }
    }

    // Очередь «подтвердить» для оригинальной обработки (Player.UpdateGamepad -> keyAccept).
    public static void QueueAccept() => Set(MainPlayer(), "keyQueueAccept", true);
    public static void QueueCancel() => Set(MainPlayer(), "keyQueueCancel", true);

    public static string LocStr(int idx)
    {
        try { return mGetLocStr?.Invoke(null, new object[] { idx }) as string; } catch { return null; }
    }

    // Название предмета из LootCatalog по (category, catalogIdx).
    public static string ItemTitle(int category, int catalogIdx)
    {
        try
        {
            var cats = Static(tLootCat, "category") as Array;
            if (cats == null || category < 0 || category >= cats.Length) return null;
            var loot = Get(cats.GetValue(category), "loot") as Array;
            if (loot == null || catalogIdx < 0 || catalogIdx >= loot.Length) return null;
            var def = loot.GetValue(catalogIdx);
            var ts = Get(def, "titleStr") as StringBuilder;
            if (ts != null && ts.Length > 0) return ts.ToString();
            if (Get(def, "title") is string[] titles && titles.Length > 0) return titles[0];
        }
        catch { }
        return null;
    }

    public static int ListCount(object list)
    {
        if (list is ICollection c) return c.Count;
        return (list as IList)?.Count ?? 0;
    }

    public static object ListItem(object list, int i)
    {
        try { return (list as IList)?[i]; } catch { return null; }
    }

    public static bool GetBool(object o, string name)
    {
        var v = Get(o, name);
        return v is bool b && b;
    }

    public static int GetInt(object o, string name)
    {
        var v = Get(o, name);
        return v is int i ? i : 0;
    }

    public static string Str(object o, string name)
    {
        var v = Get(o, name);
        return v?.ToString();
    }

    // Оригинальный переключатель хвата: equipment.twoHanded[loadoutIdx] + анимация/звук,
    // как в Character.Update (keySpecial) для оружия, не являющегося луком/посохом (type 8/10).
    public static bool ToggleTwoHanded()
    {
        LastError = null;
        try
        {
            var p = MainPlayer();
            var c = PlayerCharacter(p);
            var eq = Get(c, "equipment");
            if (c == null || eq == null) { LastError = "нет персонажа/экипировки"; return false; }
            if (!GetBool(eq, "active")) { LastError = "оружие сейчас не активно"; return false; }
            int li = GetInt(eq, "loadoutIdx");
            var two = Get(eq, "twoHanded") as bool[];
            if (two == null || li < 0 || li >= two.Length) { LastError = "двуручный режим недоступен"; return false; }
            int ci = -1;
            if (Get(eq, "loadout") is Array loadout)
            {
                try { ci = GetInt(loadout.GetValue(li, 0), "catalogIdx"); } catch { }
            }
            if (ci >= 0 && tLootCat != null)
            {
                var cats = Static(tLootCat, "category") as Array;
                var loot = cats != null && cats.Length > 0 ? Get(cats.GetValue(0), "loot") as Array : null;
                if (loot != null && ci < loot.Length)
                {
                    int type = GetInt(loot.GetValue(ci), "type");
                    if (type == 8 || type == 10) { LastError = "это оружие нельзя взять двуручным"; return false; }
                }
            }
            var stats = Get(c, "stats");
            try { stats?.GetType().GetMethod("PlayMove", Inst, null, Type.EmptyTypes, null)?.Invoke(stats, null); } catch { }
            two[li] = !two[li];
            var anim = Get(c, "anim");
            try { anim?.GetType().GetMethod("SetAnimation", Inst, null, new[] { typeof(string) }, null)?.Invoke(anim, new object[] { "land" }); } catch { }
            return true;
        }
        catch (Exception e) { LastError = e.InnerException?.Message ?? e.Message; return false; }
    }

    // Строка HUD быстрого слота: оригинальные equipment.selConsumable/selectedUseRow и PlayerInv.
    public static string QuickHudText()
    {
        try
        {
            var p = MainPlayer();
            var c = PlayerCharacter(p);
            var eq = Get(c, "equipment");
            var inv = Get(p, "playerInv");
            if (c == null || eq == null || inv == null) return "";
            var invArr = Get(inv, "inventory") as Array;
            if (invArr == null) return "";
            int row = GetInt(eq, "selectedUseRow");
            object item; int cat;
            if (row == 0)
            {
                var arr = Get(eq, "consumable") as Array;
                int i = GetInt(eq, "selConsumable");
                if (arr == null || i < 0 || i >= arr.Length) return "";
                item = arr.GetValue(i); cat = 4;
            }
            else
            {
                var arr = Get(eq, "incantation") as Array;
                int i = GetInt(eq, "selIncantation");
                if (arr == null || i < 0 || i >= arr.Length) return "";
                item = arr.GetValue(i); cat = 5;
            }
            int ci = GetInt(item, "catalogIdx");
            int ii = GetInt(item, "invIdx");
            string name = ci >= 0 ? ItemTitle(cat, ci) : null;
            int cnt = 0;
            if (ii >= 0 && ii < invArr.Length && invArr.GetValue(ii) != null)
                cnt = GetInt(invArr.GetValue(ii), "count");
            string txt = string.IsNullOrEmpty(name)
                ? (row == 0 ? "Расходник: —" : "Заклинание: —")
                : (row == 0 ? "Расходник: " : "Заклинание: ") + name + (cnt > 0 ? " ×" + cnt : "");
            int li = GetInt(eq, "loadoutIdx");
            var two = Get(eq, "twoHanded") as bool[];
            if (two != null && li >= 0 && li < two.Length)
                txt += two[li] ? " · двуручный хват" : " · одноручный хват";
            return txt;
        }
        catch { return ""; }
    }
}
