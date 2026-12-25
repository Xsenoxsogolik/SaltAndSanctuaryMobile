using System.Text;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;

namespace SasDiag;

// Контекстное сенсорное управление поверх игры.
//  * Кнопка действия появляется, когда оригинальная PlayerPrompts активировала подсказку
//    (сундук/дверь/NPC/предмет/святилище/рычаг/обелиск/бутылка). Нажатие вызывает оригинальный
//    CharCols.CheckInteraction — то же действие, что клавиша Use в игре.
//  * Несколько активных подсказок одновременно — компактный список кнопок.
//  * Диалог (оригинальный текст рисует игра): кнопка «Продолжить» → keyQueueAccept.
//  * Диалоговое меню (варианты ответа, подтверждения Да/Нет): кнопки с оригинальными пунктами
//    игры; нажатие выставляет selected и keyQueueAccept (как выбор стрелками + Enter).
//  * Уведомления о подобранных предметах — из оригинального списка Player.pickup.
public class ContextControls
{
    enum Mode { None, Interaction, DialogText, DialogMenu, Confirm }

    class CtxBtn
    {
        public string Text;      // подпись (рус.)
        public string Sub;       // оригинальный текст игры (для действия)
        public int Action;       // 0..4 — prompt index; 100+i — пункт меню; 200 — Продолжить
        public bool UsePng;
        public bool Pressed;
        public RectF Rect = new RectF();
    }

    class Notif
    {
        public string Text;
        public long StartMs;
        public long DurMs;
        public bool NewItem;
    }

    const int ActContinue = 200;
    const int ActMenuBase = 100;

    readonly Context ctx;
    readonly Handler handler;
    readonly Action invalidate;
    bool running;

    Paint panelFill, panelPressed, border, textPaint, subPaint, smallText, shadow, notifFill, notifBorder;
    Bitmap pngOpen;
    Bitmap pngNewItem;
    Typeface serif;
    Typeface serifBold;

    readonly List<CtxBtn> buttons = new();
    readonly Dictionary<int, CtxBtn> pointerBtn = new();
    Mode mode = Mode.None;
    object levelObj;                 // текущий DialogMenuLevel (для selected)
    string signature = "";
    float vis, lastFrameSec;
    long blockUntil;
    long lastDiag;
    bool musicTried;
    int lastPickupCount = -1;
    readonly HashSet<StringBuilder> patchedPromptMsgs = new();
    readonly Queue<Notif> notifs = new();
    readonly long[] notifStart = new long[4];
    readonly string[] notifText = new string[4];

    public bool DialogActive { get; private set; }
    public bool MenuActive { get; private set; }
    public bool InventoryOpen { get; private set; }
    // Открыт экран торговца (DialogMenuMgr.curLev == LEVEL_STORE(5), без перехода):
    // оверлей показывает кнопки переключения категорий (LB/RB) и страницы информации (X).
    public bool StoreActive { get; private set; }
    public int GameState { get; private set; } = -1;
    bool interactionKeepControls;
    public string QuickHud { get; private set; } = "";
    // Загрузка (gameState=3) и кредиты (4): оверлей полностью скрыт.
    public bool IsLoading => GameState < 0 || GameState == 3 || GameState == 4;
    // Титульный экран/меню (0, 2) и игровые меню (включая skill tree/hijackUpdate):
    // только стик + A (подтвердить) + B (назад).
    public bool IsMenuNav => !IsLoading && (GameState == 0 || GameState == 2 || (GameState == 1 && MenuActive));
    // Interaction: полный набор кнопок остаётся, контекстная кнопка рисуется поверх.
    public bool IsInteraction => mode == Mode.Interaction;
    public bool HidesCombat => mode == Mode.DialogText || mode == Mode.DialogMenu || mode == Mode.Confirm;
    // Dialogue/Confirmation: движение и бой заблокированы; при отсутствии своих кнопок
    // диалоговое меню переходит в режим IsMenuNav.
    public bool HidesGameplay => mode == Mode.DialogText || mode == Mode.DialogMenu || mode == Mode.Confirm;

    public ContextControls(Context c, Action invalidateCb)
    {
        ctx = c;
        invalidate = invalidateCb;
        handler = new Handler(Looper.MainLooper);

        serif = Typeface.Create("serif", TypefaceStyle.Normal);
        serifBold = Typeface.Create("serif", TypefaceStyle.Bold);

        panelFill = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(224, 14, 14, 17) };
        panelPressed = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(240, 52, 50, 44) };
        border = new Paint(PaintFlags.AntiAlias);
        border.SetStyle(Paint.Style.Stroke);
        border.Color = Color.Argb(235, 232, 226, 211);

        textPaint = new Paint(PaintFlags.AntiAlias);
        textPaint.Color = Color.Argb(248, 243, 239, 228);
        textPaint.TextAlign = Paint.Align.Center;
        textPaint.SetTypeface(serifBold);
        textPaint.SetShadowLayer(3f, 0f, 1.5f, Color.Argb(220, 0, 0, 0));

        subPaint = new Paint(PaintFlags.AntiAlias);
        subPaint.Color = Color.Argb(200, 176, 170, 156);
        subPaint.TextAlign = Paint.Align.Center;
        subPaint.SetTypeface(serif);

        smallText = new Paint(PaintFlags.AntiAlias);
        smallText.Color = Color.Argb(248, 240, 235, 222);
        smallText.TextAlign = Paint.Align.Center;
        smallText.SetTypeface(serif);
        smallText.SetShadowLayer(2.5f, 0f, 1f, Color.Argb(200, 0, 0, 0));

        shadow = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(120, 0, 0, 0) };
        notifFill = new Paint(PaintFlags.AntiAlias) { Color = Color.Argb(230, 14, 14, 17) };
        notifBorder = new Paint(PaintFlags.AntiAlias);
        notifBorder.SetStyle(Paint.Style.Stroke);
        notifBorder.Color = Color.Argb(230, 226, 220, 205);

        pngOpen = Load("context_open_button.png");
        pngNewItem = Load("notification_new_item.png");
    }

    Bitmap Load(string name)
    {
        try
        {
            using var s = ctx.Assets.Open("context/" + name);
            return BitmapFactory.DecodeStream(s);
        }
        catch { return null; }
    }

    public void Start()
    {
        if (running) return;
        running = true;
        handler.PostDelayed(Tick, 40);
    }

    public void Stop() { running = false; }

    void Tick()
    {
        if (!running) return;
        try
        {
            bool gpChanged = GamepadWatcher.Update();
            Sample();
            if (gpChanged || GamepadWatcher.HasGamepad || vis > 0.01f || TargetVis > 0.01f || buttons.Count > 0 || notifs.Count > 0)
                invalidate?.Invoke();
        }
        catch (Exception e) { Report.Add(ctx, "[ctx] ошибка обновления: " + e.GetType().Name + ": " + e.Message); }
        handler.PostDelayed(Tick, 66);
    }

    float TargetVis => mode == Mode.None ? 0f : 1f;

    static string StripGlyph(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int i = 0;
        while (i < s.Length && !char.IsLetterOrDigit(s[i])) i++;
        return s.Substring(i).Trim();
    }

    // В оригинале Prompt.msg начинается с двухсимвольного глифа ПК-клавиши и пробела
    // ("ЙЃ Open", "ИЅ Use"...). Убираем глиф из самой строки, чтобы игра не рисовала
    // клавиатурную подсказку; мобильное действие рисует наш контекстный оверлей.
    void PatchPromptMessages(object prompt)
    {
        if (!(GameBridge.Get(prompt, "msg") is StringBuilder[] msgs)) return;
        foreach (var sb in msgs)
        {
            if (sb == null || !patchedPromptMsgs.Add(sb)) continue;
            int sp = 0;
            while (sp < sb.Length && sp < 4 && sb[sp] != ' ') sp++;
            if (sp > 0 && sp < 4 && sp < sb.Length && sb[sp] == ' ')
                sb.Remove(0, sp + 1);
        }
    }

    static string RuLabel(int promptIdx, int msgIdx)
    {
        switch (promptIdx)
        {
            case 0:
                switch (msgIdx)
                {
                    case 0: return "Открыть";
                    case 1: return "Потянуть рычаг";
                    case 2: return "Прочитать";
                    case 3: return "Коснуться обелиска";
                }
                break;
            case 1: return "Подобрать";
            case 2:
                switch (msgIdx)
                {
                    case 0: case 1: return "Открыть дверь";
                    case 2: return "Пнуть лестницу";
                    case 3: return "Секретная дверь";
                    case 4: return "Секретный удар";
                    case 5: return "Переход";
                    case 6: return "Зажечь свечу";
                }
                return "Открыть дверь";
            case 3:
                switch (msgIdx)
                {
                    case 0: return "Занять святилище";
                    case 1: return "Надеть икону";
                    case 2: return "Выбрать икону";
                    case 3: return "Выбрать расходники";
                    case 4: return "Осквернить святилище";
                    case 5: return "Зажечь свечу";
                }
                return "Святилище";
            case 4:
                switch (msgIdx)
                {
                    case 0: return "Поговорить со жрецом";
                    case 1: return "Поговорить с торговцем";
                    case 2: return "Поговорить с кузнецом";
                    case 3: return "Поговорить с магом";
                    case 4: return "Молиться у алтаря";
                    case 5: return "Поговорить";
                }
                return "Поговорить";
        }
        return "Действие";
    }

    void Sample()
    {
        if (!GameBridge.Ready) GameBridge.Init();
        // Issue #19: НЕ принуждать DebugMgr.simpleDraw=true (SimpleDrawGame без неба/дальних слоёв).
        try { GfxToggle.Tick(ctx); } catch { }
        if (!musicTried) { musicTried = true; MusicFix.Attach(ctx); MusicFix.Init(Report.Input(ctx)); }
        if (VirtualGamepad.Ready) VirtualGamepad.BindToPlayer();
        int gs = GameBridge.Ready ? GameBridge.GameState() : -1;
        GameState = gs;
        var p = GameBridge.MainPlayer();
        if (p == null || !GameBridge.Ready)
        {
            DialogActive = false;
            MenuActive = false;
            InventoryOpen = false;
            StoreActive = false;
            QuickHud = "";
            if (mode != Mode.None) { mode = Mode.None; buttons.Clear(); }
            return;
        }

        TrackPickups(p);

        var inv = GameBridge.Get(p, "playerInv");
        bool invOpen = GameBridge.GetBool(inv, "active");
        InventoryOpen = invOpen;
        var dlg = GameBridge.Get(p, "dialog");
        bool dialogActive = GameBridge.GetBool(dlg, "active");
        DialogActive = dialogActive;
        var menuMgr = GameBridge.Get(p, "menuMgr");
        var dlgMenuMgr = dlg != null ? GameBridge.Get(dlg, "menuMgr") : null;
        bool dlgMenuActive = GameBridge.GetBool(dlgMenuMgr, "active");
        MenuActive = invOpen || GameBridge.GetBool(menuMgr, "active") || dlgMenuActive || (gs >= 0 && gs != 1);
        StoreActive = dialogActive && dlgMenuActive
            && GameBridge.GetInt(dlgMenuMgr, "curLev") == 5
            && GameBridge.GetInt(dlgMenuMgr, "transMode") == 0;
        try { QuickHud = GameBridge.QuickHudText(); } catch { QuickHud = ""; }

        var newMode = Mode.None;
        var list = new List<CtxBtn>();
        object newLevel = null;
        bool keepControlsInInteraction = false;

        if (dialogActive && dlg != null)
        {
            var mm = GameBridge.Get(dlg, "menuMgr");
            bool menuActive = GameBridge.GetBool(mm, "active");
            var dlgStr = GameBridge.Get(dlg, "dialogStr");
            int trans = GameBridge.GetInt(mm, "transMode");
            if (menuActive && trans == 0)
            {
                int curLev = GameBridge.GetInt(mm, "curLev");
                var levels = GameBridge.Get(mm, "menuLevel") as Array;
                if (levels != null && curLev >= 0 && curLev < levels.Length)
                {
                    var lvl = levels.GetValue(curLev);
                    newLevel = lvl;
                    bool hijackUpd = GameBridge.GetBool(lvl, "hijackUpdate");
                    var items = GameBridge.Get(lvl, "item") as Array;
                    if (!hijackUpd && items != null && items.Length > 0 && items.Length <= 8)
                    {
                        string clsName = lvl.GetType().Name;
                        bool confirm = clsName.EndsWith("YouSure") || clsName == "AcceptLevel" || clsName == "NPCQuestion";
                        for (int i = 0; i < items.Length; i++)
                        {
                            var it = items.GetValue(i);
                            string txt = MenuItemText(it);
                            if (string.IsNullOrEmpty(txt)) txt = "—";
                            if (confirm && i == 0 && txt.Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)) txt = "Да";
                            else if (confirm && i == 1 && txt.Trim().Equals("No", StringComparison.OrdinalIgnoreCase)) txt = "Нет";
                            list.Add(new CtxBtn { Text = txt, Action = ActMenuBase + i });
                        }
                        newMode = confirm ? Mode.Confirm : Mode.DialogMenu;
                    }
                }
            }
            if (newMode == Mode.None && dlgStr != null)
            {
                list.Add(new CtxBtn { Text = "Продолжить", Action = ActContinue });
                newMode = Mode.DialogText;
            }
            if (newMode == Mode.None) newLevel = null;
        }
        else if (!dialogActive && !MenuActive)
        {
            var prompts = GameBridge.Get(p, "prompts");
            var arr = GameBridge.Get(prompts, "prompt") as Array;
            if (arr != null)
            {
                for (int i = 0; i < arr.Length && i < 5; i++)
                {
                    var pr = arr.GetValue(i);
                    if (!GameBridge.GetBool(pr, "active")) continue;
                    int msgIdx = GameBridge.GetInt(pr, "msgIdx");
                    // Святилище (prompt[3]) и алтарь (prompt[4], msgIdx=4 «Молиться у алтаря»):
                    // не выключать боевое управление.
                    if (i == 3 || (i == 4 && msgIdx == 4)) keepControlsInInteraction = true;
                    string ru = RuLabel(i, msgIdx);
                    string orig = "";
                    if (GameBridge.Get(pr, "msg") is StringBuilder[] msgs && msgIdx >= 0 && msgIdx < msgs.Length && msgs[msgIdx] != null)
                        orig = Clean(msgs[msgIdx].ToString());
                    bool png = ru.StartsWith("Открыть");
                    if (png) orig = "";
                    else if (orig.Length > 0 && (orig.Equals(ru, StringComparison.OrdinalIgnoreCase) || orig.Length > 34)) orig = "";
                    list.Add(new CtxBtn { Text = ru, Sub = orig, Action = i, UsePng = png && pngOpen != null });
                }
            }
            if (list.Count > 0) newMode = Mode.Interaction;
        }
        interactionKeepControls = newMode == Mode.Interaction && keepControlsInInteraction;

        // сигнатура для лога переходов и сброса нажатий
        var sb = new StringBuilder();
        sb.Append((int)newMode).Append('|');
        foreach (var b in list) sb.Append(b.Action).Append(':').Append(b.Text).Append(';');
        string sig = sb.ToString();
        if (sig != signature)
        {
            signature = sig;
            mode = newMode;
            levelObj = newLevel;
            buttons.Clear();
            buttons.AddRange(list);
            pointerBtn.Clear();
            Report.Add(ctx, "[ctx] " + (newMode == Mode.None ? "скрыто: " + StateSummary(p, dlg) : newMode + ": " + string.Join(" | ", list.ConvertAll(x => x.Text))));
        }
        else
        {
            levelObj = newLevel;
        }

        long nowMs = SystemClock.UptimeMillis();
        if (nowMs - lastDiag >= 4000)
        {
            lastDiag = nowMs;
            MusicFix.Apply();
                        Report.Add(ctx, "[ctx] diag: " + StateSummary(p, dlg) + " ready=" + GameBridge.Ready + " pad=" + VirtualGamepad.Ready + " padErr=" + VirtualGamepad.Err + " mode=" + mode + " btns=" + buttons.Count);
        }
    }

    // Короткая сводка состояния для отчёта (только когда состояние изменилось).
    static string StateSummary(object p, object dlg)
    {
        try
        {
            var c = GameBridge.PlayerCharacter(p);
            int state = GameBridge.GetInt(c, "state");
            var loc = GameBridge.Get(c, "loc");
            int face = GameBridge.GetInt(c, "face");
            int gs = GameBridge.GameState();
            string animName = "?";
            if (c != null) animName = GameBridge.Str(GameBridge.Get(c, "anim"), "animName") ?? "?";
            int id = GameBridge.GetInt(p, "ID");
            string pp = "?";
            var prompts = GameBridge.Get(p, "prompts");
            if (prompts != null)
            {
                var pt = GameBridge.Get(prompts, "promptPoint");
                if (pt != null) pp = GameBridge.Str(pt, "X") + "," + GameBridge.Str(pt, "Y");
            }
            return $"playerID={id} state={state} gs={gs} loc={loc} anim={animName} face={face} promptPoint={pp}";
        }
        catch (Exception e) { return "summary error: " + e.Message; }
    }

    static string MenuItemText(object item)
    {
        if (item == null) return "";
        if (GameBridge.GetBool(item, "locked"))
        {
            var ls = GameBridge.Get(item, "lockStr");
            return Clean(ls?.ToString());
        }
        var give = GameBridge.Get(item, "giveStr");
        if (give != null) return Clean(give.ToString());
        var str = GameBridge.Get(item, "str") as StringBuilder[];
        if (str != null && str.Length > 0)
        {
            int selX = GameBridge.GetInt(item, "selX");
            if (selX < 0 || selX >= str.Length) selX = 0;
            return Clean(str[selX]?.ToString());
        }
        return "";
    }

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int i = 0;
        while (i < s.Length && !char.IsLetterOrDigit(s[i])) i++;
        return s.Substring(i).Trim();
    }

    // ---- уведомления о подобранных предметах (оригинальный список Player.pickup) ----
    void TrackPickups(object p)
    {
        var list = GameBridge.Get(p, "pickup");
        if (list == null) { lastPickupCount = -1; return; }
        int n = GameBridge.ListCount(list);
        if (lastPickupCount < 0) { lastPickupCount = n; return; }
        if (n > lastPickupCount)
        {
            for (int i = lastPickupCount; i < n; i++)
            {
                var it = GameBridge.ListItem(list, i);
                int cat = GameBridge.GetInt(it, "category");
                int ci = GameBridge.GetInt(it, "catalogIdx");
                int cnt = GameBridge.GetInt(it, "count");
                string name = GameBridge.ItemTitle(cat, ci);
                if (string.IsNullOrEmpty(name)) name = "предмет";
                if (cnt > 1) name += " ×" + cnt;
                PushNotif("Вы подобрали: " + name, false);
            }
        }
        lastPickupCount = n;
    }

    void PushNotif(string text, bool newItem)
    {
        if (notifs.Count >= 4) { notifs.Dequeue(); }
        notifs.Enqueue(new Notif { Text = text, StartMs = SystemClock.UptimeMillis(), DurMs = 2600, NewItem = newItem });
    }

    // ---- ввод ----

    public bool TryDown(int pointerId, float x, float y)
    {
        if (vis < 0.35f) return false;
        for (int i = buttons.Count - 1; i >= 0; i--)
        {
            var b = buttons[i];
            if (b.Rect.Width() <= 0 || !b.Rect.Contains(x, y)) continue;
            pointerBtn[pointerId] = b;
            b.Pressed = true;
            return true;
        }
        return false;
    }

    public bool TryMove(int pointerId, float x, float y)
    {
        if (!pointerBtn.TryGetValue(pointerId, out var b)) return false;
        bool inside = b.Rect.Contains(x, y);
        if (b.Pressed != inside)
        {
            b.Pressed = inside;
            if (invalidate != null) invalidate();
        }
        return true;
    }

    public bool TryUp(int pointerId, float x, float y)
    {
        if (!pointerBtn.Remove(pointerId, out var b)) return false;
        b.Pressed = false;
        if (b.Rect.Contains(x, y)) Fire(b);
        return true;
    }

    public bool HasPointer(int pointerId) => pointerBtn.ContainsKey(pointerId);

    public void CancelAll()
    {
        foreach (var b in buttons) b.Pressed = false;
        pointerBtn.Clear();
    }

    void Fire(CtxBtn b)
    {
        long now = SystemClock.UptimeMillis();
        if (now < blockUntil) return;
        blockUntil = now + 220;

        if (b.Action == ActContinue)
        {
            GameBridge.QueueAccept();
            Report.Add(ctx, "[ctx] диалог: Продолжить");
            return;
        }
        if (b.Action >= ActMenuBase)
        {
            int idx = b.Action - ActMenuBase;
            if (levelObj != null)
            {
                GameBridge.Set(levelObj, "selected", idx);
                GameBridge.QueueAccept();
                Report.Add(ctx, "[ctx] меню: выбран пункт " + idx + " «" + b.Text + "»");
            }
            return;
        }
        // контекстное действие — оригинальный CheckInteraction
        bool ok = GameBridge.FireInteraction();
        Report.Add(ctx, "[ctx] действие: " + b.Text + (ok ? "" : " (ошибка: " + GameBridge.LastError + ")"));
    }

    // ---- отрисовка ----

    public void Draw(Canvas canvas, int w, int h, float s)
    {
        if (canvas == null || w <= 0 || h <= 0) return;
        long now = SystemClock.UptimeMillis();
        if (lastFrameSec == 0) lastFrameSec = now / 1000f;
        float t = now / 1000f;
        float dt = Math.Min(0.1f, Math.Max(0.001f, t - lastFrameSec));
        lastFrameSec = t;

        float target = TargetVis;
        vis += (target - vis) * Math.Min(1f, dt * 14f);
        if (Math.Abs(target - vis) < 0.01f) vis = target;

        if (vis > 0.01f && buttons.Count > 0)
            DrawButtons(canvas, w, h, s);

        DrawNotifications(canvas, w, h, s, now);
    }

    void DrawButtons(Canvas canvas, int w, int h, float s)
    {
        int n = buttons.Count;
        if (n <= 0) return;
        s = MathF.Max(0.35f, s);
        float margin = 12f * s;
        float maxW = Math.Max(40f, w - 2f * margin);

        if (mode == Mode.Confirm && n == 2)
        {
            // Два варианта (Да/Нет) горизонтально внизу по центру.
            float bw = Math.Min(104f * s, (w - 3f * margin) / 2f);
            float confirmH = 40f * s, confirmGap = 10f * s;
            float total = bw * 2 + confirmGap;
            float x0 = (w - total) / 2f;
            float y = h - margin - confirmH;
            for (int i = 0; i < n; i++)
            {
                var b = buttons[i];
                b.Rect.Set(x0 + i * (bw + confirmGap), y, x0 + i * (bw + confirmGap) + bw, y + confirmH);
                DrawGothic(canvas, b, s, 16f, true);
            }
            return;
        }

        if (mode == Mode.DialogText)
        {
            var b = buttons[0];
            float dialogW = Math.Min(172f * s, maxW), dialogH = 40f * s;
            float x = (w - dialogW) / 2f, y = h - margin - dialogH;
            b.Rect.Set(x, y, x + dialogW, y + dialogH);
            DrawGothic(canvas, b, s, 17f, true);
            return;
        }

        // Список снизу вверх по центру экрана: помещается целиком и не залезает
        // за боевые кнопки/края даже при 5 действиях и 8 пунктах диалога.
        bool menu = mode == Mode.DialogMenu;
        float baseW = Math.Min((menu ? 230f : 180f) * s, maxW);
        float baseH = (menu ? 30f : 34f) * s;
        float gap = 5f * s;
        float totalH = n * baseH + (n - 1) * gap;
        float availH = Math.Max(60f, h - 2f * margin - 4f * s);
        float k = totalH > availH ? availH / totalH : 1f;
        float bs = s * k;
        float bh = baseH * k;
        float step = (baseH + gap) * k;
        float bottom = h - margin;
        for (int i = 0; i < n; i++)
        {
            var b = buttons[i];
            float bw = b.UsePng ? Math.Min(bh * (463f / 141f), maxW) : baseW * k;
            float x = (w - bw) / 2f;
            float y1 = bottom - i * step;
            float y0 = y1 - bh;
            b.Rect.Set(x, y0, x + bw, y1);
            if (b.UsePng) DrawPngButton(canvas, b, bs);
            else DrawGothic(canvas, b, bs, menu ? 15f : 18f, false);
        }
    }

    void DrawPngButton(Canvas canvas, CtxBtn b, float s)
    {
        if (pngOpen == null) { DrawGothic(canvas, b, s, 18f, false); return; }
        float sc = b.Pressed ? 0.96f : 1f;
        canvas.Save();
        canvas.Scale(sc, sc, b.Rect.CenterX(), b.Rect.CenterY());
        var paint = new Paint(PaintFlags.FilterBitmap | PaintFlags.AntiAlias);
        paint.Alpha = (int)(255 * Math.Clamp(vis, 0f, 1f));
        canvas.DrawBitmap(pngOpen, null, b.Rect, paint);
        canvas.Restore();
    }

    void DrawGothic(Canvas canvas, CtxBtn b, float s, float textSp, bool compact)
    {
        var r = b.Rect;
        float rad = 7f * s;
        float a = Math.Clamp(vis, 0f, 1f);
        panelFill.Alpha = (int)(224 * a);
        panelPressed.Alpha = (int)(242 * a);
        border.Alpha = (int)(235 * a);
        border.StrokeWidth = MathF.Max(1.2f, 1.6f * s);

        canvas.DrawRoundRect(r, rad, rad, b.Pressed ? panelPressed : panelFill);
        canvas.DrawRoundRect(r, rad, rad, border);
        // декоративные ромбы по углам
        float d = 2.6f * s;
        var dia = new Android.Graphics.Path();
        foreach (var (px, py) in new[] { (r.Left, r.Top), (r.Right, r.Top), (r.Left, r.Bottom), (r.Right, r.Bottom) })
        {
            dia.Reset();
            dia.MoveTo(px, py - d); dia.LineTo(px + d, py); dia.LineTo(px, py + d); dia.LineTo(px - d, py); dia.Close();
            canvas.DrawPath(dia, border);
        }

        bool two = !string.IsNullOrEmpty(b.Sub) && !compact;
        textPaint.TextSize = textSp * s * 1.02f;
        textPaint.Alpha = (int)(250 * a);
        float cx = r.CenterX();
        if (two)
        {
            float ty = r.Top + r.Height() * 0.44f;
            canvas.DrawText(b.Text, cx, ty, textPaint);
            subPaint.TextSize = 10.5f * s;
            subPaint.Alpha = (int)(205 * a);
            canvas.DrawText(b.Sub, cx, r.Top + r.Height() * 0.80f, subPaint);
        }
        else
        {
            float ty = r.CenterY() + textPaint.TextSize * 0.36f;
            canvas.DrawText(b.Text, cx, ty, textPaint);
        }
    }

    void DrawNotifications(Canvas canvas, int w, int h, float s, long now)
    {
        while (notifs.Count > 0 && now - notifs.Peek().StartMs > notifs.Peek().DurMs) notifs.Dequeue();
        int idx = 0;
        foreach (var n in notifs)
        {
            if (idx >= 4) break;
            float t = (now - n.StartMs) / 1000f;
            float dur = n.DurMs / 1000f;
            float alpha = t < 0.18f ? t / 0.18f : (t > dur - 0.45f ? Math.Max(0f, (dur - t) / 0.45f) : 1f);
            if (!n.NewItem && pngNewItem != null)
            {
                // PNG-плашка «Новый предмет!» для новых предметов, для подбора рисуем свой текст.
            }
            smallText.TextSize = 14f * s;
            float tw = smallText.MeasureText(n.Text);
            float bw = Math.Max(120f * s, tw + 44f * s);
            float bh = 34f * s;
            float x = (w - bw) / 2f;
            float y = 12f * s + idx * (bh + 6f * s);
            var r = new RectF(x, y, x + bw, y + bh);
            notifFill.Alpha = (int)(228 * alpha);
            notifBorder.Alpha = (int)(225 * alpha);
            notifBorder.StrokeWidth = MathF.Max(1.2f, 1.4f * s);
            canvas.DrawRoundRect(r, 6f * s, 6f * s, notifFill);
            canvas.DrawRoundRect(r, 6f * s, 6f * s, notifBorder);
            smallText.Alpha = (int)(250 * alpha);
            canvas.DrawText(n.Text, w / 2f, r.CenterY() + smallText.TextSize * 0.36f, smallText);
            idx++;
        }
    }
}
