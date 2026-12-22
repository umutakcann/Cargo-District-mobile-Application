using System;
using System.IO;
using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Kayıt dosyası: Application.persistentDataPath/cargo_main.json (+ bir önceki iyi kayıt .bak).
    /// Biçim web ile aynıdır (Save.Serialize); yarım yazma için önce geçici dosyaya yazılıp yer değiştirilir.
    /// </summary>
    public static class SaveStore
    {
        public static string Dir => Application.persistentDataPath;
        public static string MainPath => Path.Combine(Dir, "cargo_main.json");
        public static string BackupPath => Path.Combine(Dir, "cargo_main.bak.json");

        /// <summary>İçe aktarmadan önceki şehir (geri al için ayrı yuva).</summary>
        public static string PreImportPath => Path.Combine(Dir, "cargo_preimport.json");
        /// <summary>İçe aktarma için kullanıcının bıraktığı dosya (PC: bu klasöre kopyala).</summary>
        public static string ImportDropPath => Path.Combine(Dir, "cargo_import.json");
        public static bool WriteRaw(string path, string text, out string error)
        {
            error = null;
            try { Directory.CreateDirectory(Dir); var tmp = path + ".tmp"; File.WriteAllText(tmp, text); if (File.Exists(path)) File.Delete(path); File.Move(tmp, path); return true; }
            catch (Exception e) { error = e.Message; return false; }
        }
        public static string ReadRaw(string path) { try { return File.Exists(path) ? File.ReadAllText(path) : null; } catch { return null; } }
        public static void DeleteRaw(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
        // ---- Kayıtlı Şehirler: yeni şehir kurulunca eskisi silinmez, buraya kaldırılır
        static string CitiesDir => Path.Combine(Dir, "cities");
        public static string[] Cities()
        {
            try { if (!Directory.Exists(CitiesDir)) return new string[0]; var f = Directory.GetFiles(CitiesDir, "*.json"); Array.Sort(f, (a, b) => string.CompareOrdinal(b, a)); return f; }
            catch { return new string[0]; }
        }
        public static bool Shelve(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            try { Directory.CreateDirectory(CitiesDir); } catch { return false; }
            return WriteRaw(Path.Combine(CitiesDir, "sehir_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json"), json, out _);
        }

        public static bool Exists => File.Exists(MainPath) || File.Exists(BackupPath);

        public static bool Write(string json, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Dir);
                var tmp = MainPath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(MainPath)) File.Copy(MainPath, BackupPath, true);
                if (File.Exists(MainPath)) File.Delete(MainPath);
                File.Move(tmp, MainPath);
                return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }

        public static string ReadMain() => File.Exists(MainPath) ? File.ReadAllText(MainPath) : null;
        public static string ReadBackup() => File.Exists(BackupPath) ? File.ReadAllText(BackupPath) : null;

        public static void Delete()
        {
            try { if (File.Exists(MainPath)) File.Delete(MainPath); if (File.Exists(BackupPath)) File.Delete(BackupPath); } catch { }
        }
    }
}
