using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SasDiag;

sealed class SaveSlotInfo
{
    public int Slot;
    public bool HasSlv, HasRand, Valid, Enhanced;
    public long Size;
    public DateTime Modified;
    public string CharName;
    public string Error;
}

sealed class BackupInfo
{
    public string Id, Dir, Source;
    public DateTime Created;
    public long Size;
    public int Files;
}

sealed class ImportItem
{
    public int Slot;
    public byte[] Slv;
    public byte[] Rand;
    public string Name;
    public bool Enhanced;
}

sealed class ImportPlan
{
    public readonly List<ImportItem> Items = new();
    public readonly List<string> Errors = new();
    public bool Ok => Errors.Count == 0 && Items.Count > 0;
}

// Работа с оригинальными сохранениями Salt and Sanctuary (issue #11).
// Формат слота (оригинальный, не изменяется):
//   datN.slv  — int32 29 (StorageJob), затем Player.Write: строка "enh|v2"|"slv|v2", имя персонажа и данные;
//   datN.rand — необязательное расширение рандомайзера (Player.WriteRandomizerExt), пишется только для
//               рандомизированного персонажа; читается вместе с .slv (CharSaveList/StorageJob).
// Каталог: SpecialFolder.Personal + "Salt and Sanctuary/savedata" (на Android — files/Documents/...).
static class SaveManager
{
    public const int SaveVersion = 29;

    public static string SavesDir => Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal),
        "Salt and Sanctuary", "savedata");

    public static string BackupsDir(Android.Content.Context c) => Path.Combine(c.FilesDir.AbsolutePath, "save_backups");

    static bool IsSaveFile(string name, out int slot, out bool isRand)
    {
        slot = -1; isRand = false;
        if (string.IsNullOrEmpty(name)) return false;
        if (name.Length != 9 && name.Length != 10) { /* datN.slv = 8, datN.rand = 9 */ }
        var n = name.ToLowerInvariant();
        if (n.StartsWith("dat") && n.EndsWith(".slv") && n.Length == 8 && char.IsDigit(n[3]))
        {
            slot = n[3] - '0'; isRand = false; return true;
        }
        if (n.StartsWith("dat") && n.EndsWith(".rand") && n.Length == 9 && char.IsDigit(n[3]))
        {
            slot = n[3] - '0'; isRand = true; return true;
        }
        return false;
    }

    static bool Read7BitString(byte[] d, ref int pos, out string s)
    {
        s = null;
        int len = 0, shift = 0, p = pos;
        while (true)
        {
            if (p >= d.Length) return false;
            byte b = d[p++];
            len |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
            if (shift > 28) return false;
        }
        if (len < 0 || len > 4096 || p + len > d.Length) return false;
        s = Encoding.UTF8.GetString(d, p, len);
        pos = p + len;
        return true;
    }

    public static bool ParseSlvHeader(byte[] d, out string name, out bool enhanced, out string error)
    {
        name = null; enhanced = false; error = null;
        if (d == null || d.Length < 16) { error = "too small"; return false; }
        int ver = BitConverter.ToInt32(d, 0);
        if (ver != SaveVersion) { error = "version " + ver + " (expected 29)"; return false; }
        int pos = 4;
        if (!Read7BitString(d, ref pos, out var tag)) { error = "bad header string"; return false; }
        if (tag == "slv|v2" || tag == "enh|v2")
        {
            enhanced = tag == "enh|v2";
            if (!Read7BitString(d, ref pos, out var nm)) { error = "bad name string"; return false; }
            name = nm ?? "";
        }
        else
        {
            name = tag ?? "";   // старый формат без тега версии
        }
        if (name.Length > 64) name = name.Substring(0, 64);
        return true;
    }

    public static List<SaveSlotInfo> ListSlots()
    {
        var list = new List<SaveSlotInfo>();
        for (int i = 0; i < 10; i++)
        {
            var info = new SaveSlotInfo { Slot = i };
            try
            {
                string slv = Path.Combine(SavesDir, "dat" + i + ".slv");
                string rand = Path.Combine(SavesDir, "dat" + i + ".rand");
                info.HasRand = File.Exists(rand);
                if (File.Exists(slv))
                {
                    info.HasSlv = true;
                    var fi = new FileInfo(slv);
                    info.Size = fi.Length;
                    info.Modified = fi.LastWriteTime;
                    var data = File.ReadAllBytes(slv);
                    info.Valid = ParseSlvHeader(data, out var nm, out var enh, out var err);
                    info.CharName = nm;
                    info.Enhanced = enh;
                    info.Error = err;
                }
            }
            catch (Exception e) { info.Error = e.Message; info.Valid = false; }
            list.Add(info);
        }
        return list;
    }

    static string Sha256Hex(byte[] data)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(data)).ToLowerInvariant();
    }

    static string J(string s)
    {
        if (s == null) return "";
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: if (ch < 32) sb.Append("\\u").Append(((int)ch).ToString("x4")); else sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }

    static List<(int slot, bool rand, string path, string name)> CurrentSaveFiles()
    {
        var res = new List<(int, bool, string, string)>();
        if (!Directory.Exists(SavesDir)) return res;
        foreach (var f in Directory.GetFiles(SavesDir))
        {
            var name = Path.GetFileName(f);
            if (IsSaveFile(name, out int slot, out bool isRand)) res.Add((slot, isRand, f, name));
        }
        return res;
    }

    // ---- Резервные копии (внутренняя папка приложения files/save_backups/<id>/) ----

    public static string CreateBackup(Android.Content.Context ctx, string source, out string error)
    {
        error = null;
        try
        {
            var files = CurrentSaveFiles();
            if (files.Count == 0) { error = "no saves"; return null; }
            string root = BackupsDir(ctx);
            Directory.CreateDirectory(root);
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string dir = Path.Combine(root, id);
            int n = 2;
            while (Directory.Exists(dir)) { dir = Path.Combine(root, id + "-" + n); n++; }
            id = Path.GetFileName(dir);
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.Append("{\"format\":1,\"id\":\"").Append(J(id)).Append("\",\"createdUtc\":\"")
              .Append(DateTime.UtcNow.ToString("o")).Append("\",\"source\":\"").Append(J(source)).Append("\",\"files\":[");
            bool first = true;
            foreach (var f in files)
            {
                var data = File.ReadAllBytes(f.path);
                File.WriteAllBytes(Path.Combine(dir, f.name), data);
                if (!first) sb.Append(",");
                first = false;
                sb.Append("{\"name\":\"").Append(J(f.name)).Append("\",\"size\":").Append(data.Length)
                  .Append(",\"sha256\":\"").Append(Sha256Hex(data)).Append("\"}");
            }
            sb.Append("]}");
            File.WriteAllText(Path.Combine(dir, "meta.json"), sb.ToString());
            return id;
        }
        catch (Exception e) { error = e.Message; return null; }
    }

    public static List<BackupInfo> ListBackups(Android.Content.Context ctx)
    {
        var res = new List<BackupInfo>();
        try
        {
            string root = BackupsDir(ctx);
            if (!Directory.Exists(root)) return res;
            foreach (var dir in Directory.GetDirectories(root))
            {
                var b = new BackupInfo { Id = Path.GetFileName(dir), Dir = dir };
                try
                {
                    var files = Directory.GetFiles(dir).Where(f => IsSaveFile(Path.GetFileName(f), out _, out _)).ToList();
                    b.Files = files.Count;
                    b.Size = files.Sum(f => new FileInfo(f).Length);
                    b.Created = Directory.GetCreationTime(dir);
                    b.Source = "";
                    string meta = Path.Combine(dir, "meta.json");
                    if (File.Exists(meta))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(meta));
                        if (doc.RootElement.TryGetProperty("createdUtc", out var cu) && cu.ValueKind == JsonValueKind.String)
                        {
                            if (DateTime.TryParse(cu.GetString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
                                b.Created = dt.ToLocalTime();
                        }
                        if (doc.RootElement.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.String)
                            b.Source = s.GetString() ?? "";
                    }
                    if (b.Files > 0) res.Add(b);
                }
                catch { }
            }
        }
        catch { }
        res.Sort((a, b) => b.Created.CompareTo(a.Created));
        return res;
    }

    // Проверка целостности копии: метаданные (sha256/размеры) + заголовки .slv.
    public static bool ValidateBackup(BackupInfo b, out string error)
    {
        error = null;
        try
        {
            if (!Directory.Exists(b.Dir)) { error = "backup dir missing"; return false; }
            var files = Directory.GetFiles(b.Dir).Where(f => IsSaveFile(Path.GetFileName(f), out _, out _)).ToList();
            if (files.Count == 0) { error = "empty backup"; return false; }
            foreach (var f in files)
            {
                var name = Path.GetFileName(f);
                var data = File.ReadAllBytes(f);
                IsSaveFile(name, out _, out bool isRand);
                if (!isRand && !ParseSlvHeader(data, out _, out _, out var err))
                {
                    error = name + ": " + err; return false;
                }
            }
            string meta = Path.Combine(b.Dir, "meta.json");
            if (File.Exists(meta))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(meta));
                if (doc.RootElement.TryGetProperty("files", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        string n = el.TryGetProperty("name", out var nn) ? nn.GetString() : null;
                        if (string.IsNullOrEmpty(n)) continue;
                        string p = Path.Combine(b.Dir, n);
                        if (!File.Exists(p)) { error = "missing " + n; return false; }
                        if (el.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number)
                        {
                            if (new FileInfo(p).Length != sz.GetInt64()) { error = "size mismatch " + n; return false; }
                        }
                        if (el.TryGetProperty("sha256", out var sh) && sh.ValueKind == JsonValueKind.String)
                        {
                            var actual = Sha256Hex(File.ReadAllBytes(p));
                            if (!string.Equals(actual, sh.GetString(), StringComparison.OrdinalIgnoreCase)) { error = "sha256 mismatch " + n; return false; }
                        }
                    }
                }
            }
            return true;
        }
        catch (Exception e) { error = e.Message; return false; }
    }

    static void WriteFileAtomic(string target, byte[] data)
    {
        string dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = target + ".tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, target, true);
    }

    // Заменить всё содержимое папки сохранений набором файлов (по одному слоту: .slv + опционально .rand).
    static void ReplaceAllSaves(Dictionary<string, byte[]> files)
    {
        Directory.CreateDirectory(SavesDir);
        foreach (var f in CurrentSaveFiles()) { try { File.Delete(f.path); } catch { } }
        foreach (var kv in files) WriteFileAtomic(Path.Combine(SavesDir, kv.Key), kv.Value);
    }

    public static bool RestoreBackup(Android.Content.Context ctx, BackupInfo b, out string error)
    {
        error = null;
        string autoId = null;
        try
        {
            if (!ValidateBackup(b, out error)) return false;
            if (CurrentSaveFiles().Count > 0)
            {
                autoId = CreateBackup(ctx, "auto_restore", out var be);
                if (autoId == null) { error = "auto backup failed: " + be; return false; }
            }
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(b.Dir))
            {
                var name = Path.GetFileName(f);
                if (IsSaveFile(name, out _, out _)) files[name] = File.ReadAllBytes(f);
            }
            try
            {
                ReplaceAllSaves(files);
            }
            catch (Exception ex)
            {
                if (autoId != null) RollbackFromBackup(ctx, autoId);
                error = ex.Message; return false;
            }
            return true;
        }
        catch (Exception e) { error = e.Message; return false; }
    }

    static void RollbackFromBackup(Android.Content.Context ctx, string backupId)
    {
        try
        {
            string dir = Path.Combine(BackupsDir(ctx), backupId);
            if (!Directory.Exists(dir)) return;
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(dir))
            {
                var name = Path.GetFileName(f);
                if (IsSaveFile(name, out _, out _)) files[name] = File.ReadAllBytes(f);
            }
            ReplaceAllSaves(files);
        }
        catch { }
    }

    public static bool DeleteBackup(BackupInfo b, out string error)
    {
        error = null;
        try
        {
            if (Directory.Exists(b.Dir)) Directory.Delete(b.Dir, true);
            return true;
        }
        catch (Exception e) { error = e.Message; return false; }
    }

    // ---- Экспорт архива ----

    public static byte[] BuildExportZip(int slot, out string suggestedName, out string error)
    {
        error = null;
        suggestedName = null;
        try
        {
            string slv = Path.Combine(SavesDir, "dat" + slot + ".slv");
            string rand = Path.Combine(SavesDir, "dat" + slot + ".rand");
            if (!File.Exists(slv)) { error = "no save in slot " + (slot + 1); return null; }
            var slvData = File.ReadAllBytes(slv);
            if (!ParseSlvHeader(slvData, out var nm, out _, out var e)) { error = e; return null; }
            byte[] randData = File.Exists(rand) ? File.ReadAllBytes(rand) : null;
            suggestedName = "sas_save_slot" + (slot + 1) + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[] data)
                {
                    var en = zip.CreateEntry(name, CompressionLevel.Optimal);
                    using var es = en.Open();
                    es.Write(data, 0, data.Length);
                }
                Add("dat" + slot + ".slv", slvData);
                if (randData != null) Add("dat" + slot + ".rand", randData);

                var sb = new StringBuilder();
                sb.Append("{\"format\":1,\"kind\":\"sas_save_export\",\"createdUtc\":\"").Append(DateTime.UtcNow.ToString("o"))
                  .Append("\",\"game\":\"Salt and Sanctuary\",\"platform\":\"android\",\"slot\":").Append(slot)
                  .Append(",\"charName\":\"").Append(J(nm ?? "")).Append("\",\"files\":[");
                sb.Append("{\"name\":\"dat").Append(slot).Append(".slv\",\"size\":").Append(slvData.Length)
                  .Append(",\"sha256\":\"").Append(Sha256Hex(slvData)).Append("\"}");
                if (randData != null)
                    sb.Append(",{\"name\":\"dat").Append(slot).Append(".rand\",\"size\":").Append(randData.Length)
                      .Append(",\"sha256\":\"").Append(Sha256Hex(randData)).Append("\"}");
                sb.Append("]}");
                Add("sas_save.json", Encoding.UTF8.GetBytes(sb.ToString()));
            }
            return ms.ToArray();
        }
        catch (Exception e) { error = e.Message; return null; }
    }

    // ---- Импорт: zip-архив экспорта или отдельные datN.slv / datN.rand ----

    public static ImportPlan ParseImport(List<(string name, byte[] data)> picked)
    {
        var plan = new ImportPlan();
        if (picked == null || picked.Count == 0) { plan.Errors.Add("no files"); return plan; }

        var raw = new List<(string name, byte[] data)>();
        var zipItem = picked.FirstOrDefault(p => p.name != null && p.name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        if (zipItem.data == null && picked.Count == 1 && picked[0].data != null && picked[0].data.Length > 4 &&
            picked[0].data[0] == 'P' && picked[0].data[1] == 'K')
            zipItem = picked[0];

        if (zipItem.data != null)
        {
            try
            {
                using var ms = new MemoryStream(zipItem.data);
                using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
                var members = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                byte[] metaBytes = null;
                foreach (var en in zip.Entries)
                {
                    if (string.IsNullOrEmpty(en.Name)) continue; // каталог
                    var baseName = Path.GetFileName(en.FullName.Replace('\\', '/'));
                    using var es = en.Open();
                    using var buf = new MemoryStream();
                    es.CopyTo(buf);
                    if (string.Equals(baseName, "sas_save.json", StringComparison.OrdinalIgnoreCase) && metaBytes == null)
                    {
                        metaBytes = buf.ToArray();
                        continue;
                    }
                    if (IsSaveFile(baseName, out _, out _) && !members.ContainsKey(baseName))
                        members[baseName] = buf.ToArray();
                }
                if (members.Count == 0) plan.Errors.Add("archive has no datN.slv/datN.rand");
                // Проверка контрольных сумм из sas_save.json (если он есть).
                if (metaBytes != null)
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(metaBytes));
                        if (doc.RootElement.TryGetProperty("files", out var arr) && arr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var el in arr.EnumerateArray())
                            {
                                string n = el.TryGetProperty("name", out var nn) ? nn.GetString() : null;
                                if (string.IsNullOrEmpty(n)) continue;
                                if (!members.TryGetValue(n, out var data)) { plan.Errors.Add("archive missing " + n); continue; }
                                if (el.TryGetProperty("sha256", out var sh) && sh.ValueKind == JsonValueKind.String)
                                {
                                    if (!string.Equals(Sha256Hex(data), sh.GetString(), StringComparison.OrdinalIgnoreCase))
                                        plan.Errors.Add("checksum mismatch: " + n);
                                }
                            }
                        }
                    }
                    catch (Exception e) { plan.Errors.Add("bad sas_save.json: " + e.Message); }
                }
                foreach (var kv in members)
                {
                    if (IsSaveFile(kv.Key, out _, out _)) raw.Add((kv.Key, kv.Value));
                }
            }
            catch (Exception e) { plan.Errors.Add("bad zip: " + e.Message); }
        }
        else
        {
            raw = picked;
        }

        // Раскладка по слотам
        var slv = new Dictionary<int, (string name, byte[] data)>();
        var rnd = new Dictionary<int, (string name, byte[] data)>();
        foreach (var f in raw)
        {
            if (!IsSaveFile(f.name, out int slot, out bool isRand))
            {
                plan.Errors.Add("unexpected file: " + f.name);
                continue;
            }
            if (isRand) { if (!rnd.ContainsKey(slot)) rnd[slot] = f; }
            else { if (!slv.ContainsKey(slot)) slv[slot] = f; }
        }
        if (slv.Count == 0) plan.Errors.Add("no datN.slv found");
        foreach (var kv in slv.OrderBy(k => k.Key))
        {
            var data = kv.Value.data;
            if (!ParseSlvHeader(data, out var nm, out var enh, out var err))
            {
                plan.Errors.Add(kv.Value.name + ": " + err);
                continue;
            }
            plan.Items.Add(new ImportItem
            {
                Slot = kv.Key, Slv = data, Name = nm, Enhanced = enh,
                Rand = rnd.TryGetValue(kv.Key, out var r) ? r.data : null
            });
        }
        return plan;
    }

    public static bool ApplyImport(Android.Content.Context ctx, ImportPlan plan, out string message, out string error)
    {
        message = null; error = null;
        string autoId = null;
        try
        {
            if (plan == null || !plan.Ok) { error = "invalid import plan"; return false; }
            Directory.CreateDirectory(SavesDir);
            if (CurrentSaveFiles().Count > 0)
            {
                autoId = CreateBackup(ctx, "auto_import", out var be);
                if (autoId == null) { error = "auto backup failed: " + be; return false; }
            }
            try
            {
                foreach (var it in plan.Items)
                {
                    string slvTarget = Path.Combine(SavesDir, "dat" + it.Slot + ".slv");
                    string randTarget = Path.Combine(SavesDir, "dat" + it.Slot + ".rand");
                    // .rand удаляем/пишем согласованно со .slv, чтобы не остался старый файл от другого персонажа
                    WriteFileAtomic(slvTarget, it.Slv);
                    if (it.Rand != null) WriteFileAtomic(randTarget, it.Rand);
                    else if (File.Exists(randTarget)) File.Delete(randTarget);
                }
            }
            catch (Exception ex)
            {
                if (autoId != null) RollbackFromBackup(ctx, autoId);
                error = ex.Message; return false;
            }
            message = string.Join(", ", plan.Items.Select(i => "slot " + (i.Slot + 1) + " \"" + (i.Name ?? "") + "\""));
            return true;
        }
        catch (Exception e) { error = e.Message; return false; }
    }
}
