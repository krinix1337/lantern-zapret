using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapretStudio
{
    // ================= Ядро: вся работа с zapret (без изменения его логики) =================
    // Приложение — только исполнительный слой поверх существующих bat/winws/службы.
    static partial class Core
    {
        public static string Root;
        // Версия читается из метаданных сборки (AssemblyInfo.cs) — не хардкодится.
        static string _appVer;
        public static string AppVersion
        {
            get
            {
                if (_appVer == null)
                {
                    try
                    {
                        var asm = System.Reflection.Assembly.GetEntryAssembly();
                        var attr = (System.Reflection.AssemblyInformationalVersionAttribute)
                            Attribute.GetCustomAttribute(asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
                        _appVer = attr != null ? attr.InformationalVersion : "0.0";
                    }
                    catch { _appVer = "0.0"; }
                }
                return _appVer;
            }
        }
        public const string AppName = "Lantern";   // отображаемое имя приложения
        // Ссылки приложения — единый источник в Endpoints (Core.Endpoints.cs).
        public static string AppRepo { get { return Endpoints.AppRepo; } }
        public static string AppReleaseApi { get { return Endpoints.AppReleaseApi; } }

// Корень может быть не найден до первичной загрузки zapret: все пути в этом
// случае откатываются к каталогу exe вместо NRE из Path.Combine(null,...).
static string SafeRoot { get { return string.IsNullOrEmpty(Root) ? AppDomain.CurrentDomain.BaseDirectory : Root; } }

public static string Bin        { get { if (_bin == null) _bin = Path.Combine(SafeRoot, "bin") + sep; return _bin; } }
        public static string Lists      { get { if (_lists == null) _lists = Path.Combine(SafeRoot, "lists") + sep; return _lists; } }
        public static string LuaDir     { get { if (_luaDir == null) _luaDir = Path.Combine(SafeRoot, "lua") + sep; return _luaDir; } }
        public static string UtilsDir   { get { if (_utilsDir == null) _utilsDir = Path.Combine(SafeRoot, "utils"); return _utilsDir; } }
        public static string Winws1Exe  { get { if (_winws1Exe == null) _winws1Exe = Path.Combine(SafeRoot, "bin", "winws.exe"); return _winws1Exe; } }
        public static string Winws2Exe  { get { if (_winws2Exe == null) _winws2Exe = Path.Combine(SafeRoot, "bin", "winws2.exe"); return _winws2Exe; } }
        public static bool IsZapret2    { get { return File.Exists(Winws2Exe); } }
        public static string WinwsExe   { get { return File.Exists(Winws2Exe) ? Winws2Exe : Winws1Exe; } }
        public static string WinDivertSys { get { if (_wdSys == null) _wdSys = Path.Combine(SafeRoot, "bin", "WinDivert64.sys"); return _wdSys; } }
        public static string GameFlag   { get { if (_gameFlag == null) _gameFlag = Path.Combine(SafeRoot, "utils", "game_filter.enabled"); return _gameFlag; } }
        public static string YoutubeWsFlag { get { if (_youtubeWsFlag == null) _youtubeWsFlag = Path.Combine(SafeRoot, "utils", "youtube_ws.enabled"); return _youtubeWsFlag; } }
        public static string ConfigFile
        {
            get
            {
                if (_configFile == null)
                {
                    if (string.IsNullOrEmpty(Root))
                        _configFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gui-config.ini");
                    else
                        _configFile = Path.Combine(Root, "utils", "gui-config.ini");
                }
                return _configFile;
            }
        }
        public static string TargetsFile{ get { if (_targetsFile == null) _targetsFile = Path.Combine(SafeRoot, "utils", "targets.txt"); return _targetsFile; } }
        public static string IpsetFile  { get { if (_ipsetFile == null) _ipsetFile = Path.Combine(SafeRoot, "lists", "ipset-all.txt"); return _ipsetFile; } }
        public static string LocalVersionFile { get { if (_localVerFile == null) _localVerFile = Path.Combine(SafeRoot, "service.bat"); return _localVerFile; } }
        public const string ServiceName = "zapret";

        static string sep { get { return Path.DirectorySeparatorChar.ToString(); } }
        static string _bin, _lists, _luaDir, _utilsDir, _winws1Exe, _winws2Exe, _wdSys, _gameFlag, _youtubeWsFlag, _configFile, _targetsFile, _ipsetFile, _localVerFile;

        public static bool HasZapretBinary(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            return File.Exists(Path.Combine(dir, "bin", "winws2.exe")) || File.Exists(Path.Combine(dir, "bin", "winws.exe"));
        }

        public static bool SupportsYoutubeWs()
        {
            if (!IsZapret2) return false;
            if (File.Exists(Path.Combine(SafeRoot, "lua", "wssize-retry.lua"))) return true;
            try
            {
                foreach (var bat in Directory.GetFiles(Root, "general*.bat"))
                {
                    if (File.ReadAllText(bat).IndexOf("%YoutubeWS", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            catch { }
            return false;
        }

        public static string ResolveWinwsExe(string exeName)
        {
            if (string.Equals(exeName, "winws2.exe", StringComparison.OrdinalIgnoreCase)) return Winws2Exe;
            if (string.Equals(exeName, "winws.exe", StringComparison.OrdinalIgnoreCase)) return Winws1Exe;
            return WinwsExe;
        }

        public static bool ZapretPrereleaseChannel
        {
            get { return GetBool("zapret_prerelease", false); }
            set { SetBool("zapret_prerelease", value); SaveConfig(); }
        }

        public static string ZapretFingerprint()
        {
            try
            {
                string exe = File.Exists(Winws2Exe) ? Winws2Exe : Winws1Exe;
                if (!File.Exists(exe)) return null;
                var ei = new FileInfo(exe);
                string verHash = File.Exists(LocalVersionFile) ? (Sha256OfFile(LocalVersionFile) ?? "0") : "0";
                return Path.GetFileName(exe).ToLowerInvariant() + ":" + ei.Length + ":" + ei.LastWriteTimeUtc.Ticks + ":" + verHash;
            }
            catch { return null; }
        }

        public static void ZapretMarkInstalled(string version)
        {
            try
            {
                string fp = ZapretFingerprint();
                if (string.IsNullOrEmpty(version) || string.IsNullOrEmpty(fp)) Unset("zapret_installed");
                else Set("zapret_installed", version.Trim() + "|" + fp);
                SaveConfig();
            }
            catch { }
        }

        public static string ZapretStampVersion()
        {
            try
            {
                string raw = Get("zapret_installed", null);
                if (string.IsNullOrEmpty(raw)) return null;
                int sepIdx = raw.IndexOf('|');
                if (sepIdx <= 0) return null;
                string tag = raw.Substring(0, sepIdx).Trim();
                string fp = raw.Substring(sepIdx + 1).Trim();
                string cur = ZapretFingerprint();
                if (string.IsNullOrEmpty(tag) || string.IsNullOrEmpty(cur) || fp != cur) return null;
                return tag;
            }
            catch { return null; }
        }

        // Локальная версия сборки zapret (установленный штамп или service.bat)
        public static string ZapretVersion()
        {
            string stamped = ZapretStampVersion();
            if (!string.IsNullOrEmpty(stamped)) return stamped;
            try
            {
                foreach (var l in File.ReadAllLines(LocalVersionFile))
                {
                    var m = Regex.Match(l, "LOCAL_VERSION=([0-9A-Za-z.\\-]+)");
                    if (m.Success) return m.Groups[1].Value;
                }
            }
            catch { }
            return "?";
        }

        public static bool LocateRoot()
        {
            // 1) поиск от каталога exe вверх — только каталог exe и его родитель.
            // Раньше поиск шёл на 6 уровней, вплоть до корня диска: обычный
            // пользователь может создать C:\zapret\bin\winws.exe, и приложение с
            // правами администратора приняло бы этот корень и запустило чужой
            // winws (в том числе службой SYSTEM). Корень диска не проверяем никогда.
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 2 && dir != null; i++)
            {
                string trimmed = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string driveRoot = Path.GetPathRoot(dir) ?? "";
                if (trimmed.Length == 0 || string.Equals(trimmed, driveRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                    break;
                if (HasZapretBinary(dir)) { SetRoot(dir); return true; }
                // Приложение скачивает компоненты в подпапку «zapret» рядом с exe,
                // поэтому поиск только вверх её не видел: после потери gui-config.ini
                // (например, при переустановке) уже загруженные bin/lists считались
                // отсутствующими и открывалось окно повторной загрузки.
                string nested = Path.Combine(dir, "zapret");
                if (HasZapretBinary(nested)) { SetRoot(nested); return true; }
                var parent = Directory.GetParent(dir.TrimEnd(Path.DirectorySeparatorChar));
                if (parent == null) break;
                dir = parent.FullName;
            }
            // 2) из сохранённого пути
            try
            {
                var cfgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gui-config.ini");
                if (File.Exists(cfgPath))
                    foreach (var line in File.ReadAllLines(cfgPath))
                    {
                        // SaveConfig пишет "ключ = значение" (с пробелами вокруг «=»),
                        // поэтому разбираем так же, как LoadConfig, а не по StartsWith("root=").
                        string s = line.Trim();
                        int eq = s.IndexOf('=');
                        if (eq <= 0) continue;
                        if (!s.Substring(0, eq).Trim().Equals("root", StringComparison.OrdinalIgnoreCase)) continue;
                        var p = s.Substring(eq + 1).Trim();
                        if (p.Length > 0 && HasZapretBinary(p)) { SetRoot(p); return true; }
                    }
            }
            catch { }
            return false;
        }

        // path == null допустим: так вызывающая сторона возвращает «корень неизвестен»
        // (например, тест восстанавливает исходное состояние).
        public static void SetRoot(string path)
        {
            InvalidatePaths();
            Root = string.IsNullOrEmpty(path) ? path : path.TrimEnd(Path.DirectorySeparatorChar);
            // ConfigFile зависит от Root, а словарь в памяти один на процесс.
            // Без сброса флага Get() продолжал отдавать значения из файла старого
            // корня, а SaveConfig() записывал их уже в файл нового, так выбранная
            // папка zapret теряла last_strategy, favorites и ipset_enabled.
            _cfgLoaded = false;
        }

        static void InvalidatePaths()
        {
            _bin = _lists = _luaDir = _utilsDir = _winws1Exe = _winws2Exe = _wdSys = _gameFlag = _youtubeWsFlag = _configFile = _targetsFile = _ipsetFile = _localVerFile = null;
        }

        public static string FmtTime(TimeSpan t)
        {
            if (t.TotalMinutes >= 1) return (int)t.TotalMinutes + " " + Loc.T("time.min") + " " + t.Seconds + " " + Loc.T("time.sec");
            string sep = Loc.Lang == "ru" ? "," : ".";
            return t.Seconds + sep + (t.Milliseconds / 100) + " " + Loc.T("time.sec");
        }

        // Барьер для параллельных проб.
        //
        // Прежний код держал ManualResetEvent в using-блоке и звал Set() из воркеров:
        // если ожидающая сторона выходила по тайм-ауту (для проб это норма, а не
        // исключение), отставший воркер обращался к уже освобождённому хендлу и
        // получал ObjectDisposedException в потоке пула — то есть падение процесса.
        // Здесь нет unmanaged-хендла и нет Dispose: Signal() после тайм-аута
        // безвреден.
        public sealed class WorkBarrier
        {
            readonly object _gate = new object();
            int _remaining;

            public WorkBarrier(int count) { _remaining = count; }

            // Вызывать ровно один раз на каждую единицу работы (лучше из finally).
            public void Signal()
            {
                lock (_gate)
                {
                    if (_remaining > 0 && --_remaining == 0)
                        System.Threading.Monitor.PulseAll(_gate);
                }
            }

            // true — все воркеры отчитались, false — истёк тайм-аут.
            public bool Wait(int timeoutMs)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                lock (_gate)
                {
                    while (_remaining > 0)
                    {
                        int left = timeoutMs - (int)sw.ElapsedMilliseconds;
                        if (left <= 0) return false;
                        System.Threading.Monitor.Wait(_gate, left);
                    }
                    return true;
                }
            }
        }
    }
}
