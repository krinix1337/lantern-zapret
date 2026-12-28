using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapretStudio
{
    // Стратегии, игровой фильтр, IPSet-фильтр, пользовательские списки.
    static partial class Core
    {
        public static List<string> GetStrategyFiles()
        {
            try
            {
                return Directory.GetFiles(Root, "general*.bat")
                    .Select(Path.GetFileName)
                    .OrderBy(NaturalKey, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        public static string ResolveAvailableStrategy(string preferred)
        {
            var files = GetStrategyFiles();
            if (files.Count == 0) return null;
            if (!string.IsNullOrEmpty(preferred))
            {
                foreach (var f in files)
                    if (string.Equals(f, preferred, StringComparison.OrdinalIgnoreCase)) return f;
            }
            return files[0];
        }

        static readonly Regex _naturalKeyRegex = new Regex("[0-9]+", RegexOptions.Compiled);
        // public: покрывается юнит-тестом SelfTest.
        public static string NaturalKey(string s)
        { return _naturalKeyRegex.Replace(s, m => m.Value.PadLeft(8, '0')); }

        // Кэш последних результатов проверки стратегий (показывается бейджем на карточке).
        internal sealed class SavedStratScore
        {
            public int Ok;
            public int Total;
            public string Date; // yyyy-MM-dd
        }

        static Dictionary<string, SavedStratScore> _stratScores;
        static readonly object _stratScoresLock = new object();

        static string StratScoresFile
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    AppName, "strat-scores.txt");
            }
        }

        static void EnsureStratScoresLoaded()
        {
            if (_stratScores != null) return;
            var d = new Dictionary<string, SavedStratScore>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = StratScoresFile;
                if (File.Exists(path))
                {
                    foreach (var raw in File.ReadAllLines(path))
                    {
                        var parts = (raw ?? "").Split('|');
                        if (parts.Length < 4) continue;
                        int ok, total;
                        if (!int.TryParse(parts[1], out ok) || !int.TryParse(parts[2], out total) || total <= 0) continue;
                        string key = parts[0].Trim();
                        if (key.Length == 0) continue;
                        d[key] = new SavedStratScore { Ok = ok, Total = total, Date = parts[3].Trim() };
                    }
                }
            }
            catch { }
            _stratScores = d;
        }

        internal static void RecordStrategyScore(string file, int ok, int total)
        {
            if (string.IsNullOrEmpty(file) || total <= 0) return;
            lock (_stratScoresLock)
            {
                EnsureStratScoresLoaded();
                _stratScores[file] = new SavedStratScore
                {
                    Ok = ok,
                    Total = total,
                    Date = DateTime.Now.ToString("yyyy-MM-dd")
                };
            }
        }

        internal static void FlushStrategyScores()
        {
            string text;
            lock (_stratScoresLock)
            {
                if (_stratScores == null) return;
                var sb = new StringBuilder();
                foreach (var kv in _stratScores)
                    sb.AppendLine(kv.Key + "|" + kv.Value.Ok + "|" + kv.Value.Total + "|" + kv.Value.Date);
                text = sb.ToString();
            }
            try { WriteFileAtomic(StratScoresFile, text); } catch { }
        }

        internal static SavedStratScore GetStrategyScore(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            lock (_stratScoresLock)
            {
                EnsureStratScoresLoaded();
                SavedStratScore sc;
                return _stratScores.TryGetValue(file, out sc) ? sc : null;
            }
        }

        internal static string StrategyScoresSignature()
        {
            lock (_stratScoresLock)
            {
                EnsureStratScoresLoaded();
                var keys = _stratScores.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
                var sb = new StringBuilder();
                foreach (var k in keys)
                {
                    var v = _stratScores[k];
                    sb.Append(k).Append(':').Append(v.Ok).Append('/').Append(v.Total).Append('@').Append(v.Date).Append(';');
                }
                return sb.ToString();
            }
        }

        // Избранные стратегии: один список на всё приложение, чтобы звёзды
        // на странице стратегий и массовое добавление после проверки писали
        // в один и тот же ключ gui-config.ini.
        public static List<string> GetFavoriteStrategies()
        {
            var list = new List<string>();
            try
            {
                foreach (var part in Get("favorites", "").Split('|'))
                {
                    string f = part.Trim();
                    if (f.Length > 0 && !list.Contains(f)) list.Add(f);
                }
            }
            catch { }
            return list;
        }

        public static void SetFavoriteStrategies(IEnumerable<string> files)
        {
            var list = new List<string>();
            if (files != null)
                foreach (var f in files)
                {
                    string t = (f ?? "").Trim();
                    if (t.Length > 0 && !list.Contains(t)) list.Add(t);
                }
            Set("favorites", string.Join("|", list.ToArray()));
            SaveConfig();
        }

        // Возвращает число реально добавленных: уже отмеченные не дублируются.
        public static int AddFavoriteStrategies(IEnumerable<string> files)
        {
            var list = GetFavoriteStrategies();
            int added = 0;
            if (files != null)
                foreach (var f in files)
                {
                    string t = (f ?? "").Trim();
                    if (t.Length == 0 || list.Contains(t)) continue;
                    list.Add(t);
                    added++;
                }
            if (added > 0) SetFavoriteStrategies(list);
            return added;
        }

        // Результаты проверки стратегий кладём туда же, куда service.bat →
        // «Проверить стратегии» (utils/test zapret.ps1): utils\test results.
        public static string SaveStrategyTestResults(string text)
        {
            try
            {
                string dir = Path.Combine(UtilsDir, "test results");
                Directory.CreateDirectory(dir);
                string baseName = "test_results_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string path = Path.Combine(dir, baseName + ".txt");
                int n = 2;
                while (File.Exists(path))
                    path = Path.Combine(dir, baseName + "_" + n++ + ".txt");
                File.WriteAllText(path, text ?? "", new UTF8Encoding(true));
                return path;
            }
            catch { return null; }
        }

        // Категория по имени файла (General / ALT / FAKE / SIMPLE / YouTube / EXP / Другая)
        public static string CategoryOf(string bat)
        {
            string n = Path.GetFileName(bat ?? "").Trim().ToUpperInvariant();
            if (n.Contains("YOUTUBE")) return "YouTube";
            if (n.Contains("EXP"))     return "EXP";
            if (n.Contains("SIMPLE"))  return "SIMPLE";
            if (n.Contains("FAKE"))    return "FAKE";
            if (n.Contains("ALT"))     return "ALT";
            if (n.Equals("GENERAL.BAT", StringComparison.OrdinalIgnoreCase)) return "General";
            return Loc.T("cat.other");
        }

        static readonly Dictionary<string, string> _descCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly object _descCacheLock = new object();

        // Точное техническое описание по реальным флагам внутри .bat (поддерживает
        // как winws 1.x (--dpi-desync), так и winws2 2.x (--lua-desync)).
        public static string DescriptionOf(string bat)
        {
            if (string.IsNullOrEmpty(bat)) return Loc.T("desc.custom");
            string file = Path.GetFileName(bat);
            string full = string.IsNullOrEmpty(Root) ? null : Path.Combine(Root, file);
            try
            {
                if (!string.IsNullOrEmpty(full) && File.Exists(full))
                {
                    long ticks = File.GetLastWriteTimeUtc(full).Ticks;
                    bool isEn = Loc.Lang == "en";
                    string key = (isEn ? "en|" : "ru|") + full + "|" + ticks;
                    lock (_descCacheLock)
                    {
                        string cached;
                        if (_descCache.TryGetValue(key, out cached)) return cached;
                    }
                    string built = BuildStrategyDescription(file, File.ReadAllText(full), isEn);
                    if (!string.IsNullOrEmpty(built))
                    {
                        lock (_descCacheLock)
                        {
                            if (_descCache.Count > 128) _descCache.Clear();
                            _descCache[key] = built;
                        }
                        return built;
                    }
                }
            }
            catch { }

            string fallback = BuildStrategyDescription(file, null, Loc.Lang == "en");
            if (!string.IsNullOrEmpty(fallback)) return fallback;

            string cat = CategoryOf(bat);
            switch (cat)
            {
                case "General": return Loc.T("desc.general");
                case "ALT":     return Loc.T("desc.alt");
                case "FAKE":    return Loc.T("desc.fake");
                case "SIMPLE":  return Loc.T("desc.simple");
                default:        return Loc.T("desc.custom");
            }
        }

        static string BuildStrategyDescription(string file, string txt, bool isEn)
        {
            string upper = Path.GetFileName(file ?? "").Trim().ToUpperInvariant();
            bool hasQuicUp = !string.IsNullOrEmpty(txt) && txt.IndexOf("quic_upgrade", StringComparison.OrdinalIgnoreCase) >= 0;

            switch (upper)
            {
                case "GENERAL.BAT": return Loc.T("sdesc.general");
                case "GENERAL (ALT).BAT": return Loc.T("sdesc.alt");
                case "GENERAL (ALT2).BAT": return Loc.T("sdesc.alt2");
                case "GENERAL (ALT3).BAT": return Loc.T("sdesc.alt3");
                case "GENERAL (ALT4).BAT": return Loc.T("sdesc.alt4");
                case "GENERAL (ALT5).BAT": return Loc.T("sdesc.alt5");
                case "GENERAL (ALT6).BAT": return Loc.T("sdesc.alt6");
                case "GENERAL (ALT7).BAT": return Loc.T("sdesc.alt7");
                case "GENERAL (ALT8).BAT": return Loc.T("sdesc.alt8");
                case "GENERAL (ALT9).BAT": return Loc.T("sdesc.alt9");
                case "GENERAL (ALT10).BAT": return Loc.T("sdesc.alt10");
                case "GENERAL (ALT11).BAT": return Loc.T("sdesc.alt11");
                case "GENERAL (ALT12).BAT": return Loc.T("sdesc.alt12");
                case "GENERAL (ALT13).BAT": return Loc.T(hasQuicUp ? "sdesc.alt13.quic" : "sdesc.alt13");
                case "GENERAL (ALT14).BAT": return Loc.T("sdesc.alt14");
                case "GENERAL (EXP).BAT": return Loc.T("sdesc.exp");
                case "GENERAL (FAKE TLS AUTO).BAT": return Loc.T("sdesc.fake");
                case "GENERAL (FAKE TLS AUTO ALT).BAT": return Loc.T("sdesc.fakeAlt");
                case "GENERAL (FAKE TLS AUTO ALT2).BAT": return Loc.T("sdesc.fakeAlt2");
                case "GENERAL (FAKE TLS AUTO ALT3).BAT": return Loc.T("sdesc.fakeAlt3");
                case "GENERAL (FAKE TLS AUTO ALT4).BAT": return Loc.T("sdesc.fakeAlt4");
                case "GENERAL (SIMPLE FAKE).BAT": return Loc.T("sdesc.simple");
                case "GENERAL (SIMPLE FAKE ALT).BAT": return Loc.T("sdesc.simpleAlt");
                case "GENERAL (SIMPLE FAKE ALT2).BAT": return Loc.T("sdesc.simpleAlt2");
                case "GENERAL (YOUTUBE WS).BAT": return Loc.T("sdesc.ytws");
                case "GENERAL (YOUTUBE WS2).BAT": return Loc.T("sdesc.ytws2");
            }

            if (string.IsNullOrEmpty(txt)) return null;
            bool isV2 = txt.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isV1 = !isV2 && txt.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isV2 && !isV1) return Loc.T("desc.custom");

            var traits = new List<string>();
            if (txt.IndexOf("wssize", StringComparison.OrdinalIgnoreCase) >= 0)
                traits.Add(isEn ? "YouTube TCP window shrink" : "сжатие TCP-окна для YouTube");
            if (hasQuicUp)
                traits.Add(isEn ? "enhanced QUIC bypass" : "улучшенный обход QUIC");
            if (txt.IndexOf("hostfakesplit", StringComparison.OrdinalIgnoreCase) >= 0)
                traits.Add(isEn ? "domain spoofing" : "подмена домена");
            if (txt.IndexOf("multisplit", StringComparison.OrdinalIgnoreCase) >= 0
                || txt.IndexOf("fakedsplit", StringComparison.OrdinalIgnoreCase) >= 0)
                traits.Add(isEn ? "packet splitting" : "нарезка пакетов");
            if (txt.IndexOf("multidisorder", StringComparison.OrdinalIgnoreCase) >= 0
                || Regex.IsMatch(txt, @"--dpi-desync=[^\s^]*disorder", RegexOptions.IgnoreCase))
                traits.Add(isEn ? "packet reordering" : "смена порядка пакетов");
            if (txt.IndexOf("fake_default_tls", StringComparison.OrdinalIgnoreCase) >= 0
                || txt.IndexOf("fake:blob=tls_", StringComparison.OrdinalIgnoreCase) >= 0
                || Regex.IsMatch(txt, @"--dpi-desync=[^\s^]*fake", RegexOptions.IgnoreCase))
                traits.Add(isEn ? "fake TLS" : "фейковый TLS");

            if (traits.Count == 0) return Loc.T("desc.custom");
            string head = isEn ? "Custom strategy: " : "Пользовательская стратегия: ";
            return head + string.Join(", ", traits.ToArray()) + ".";
        }

        public static string PrettyName(string bat)
        {
            string n = bat;
            if (n.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            return n;
        }

        // ---------- Game filter ----------
        public static string GameMode
        {
            get
            {
                try
                {
                    if (!File.Exists(GameFlag)) return "off";
                    string[] lines = File.ReadAllLines(GameFlag);
                    foreach (var line in lines)
                    {
                        var t = line.Trim();
                        if (t.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))
                        {
                            string m = t.Substring(5).Trim().ToLowerInvariant();
                            if (m == "all" || m == "tcp" || m == "udp" || m == "off") return m;
                        }
                    }
                    string v = File.ReadAllText(GameFlag).Trim().ToLowerInvariant();
                    if (v == "all" || v == "tcp" || v == "udp" || v == "off") return v;
                    return "off";
                }
                catch { return "off"; }
            }
            set
            {
                try
                {
                    SaveGameFilter(value, GameFilterTcpPorts, GameFilterUdpPorts);
                }
                catch { }
            }
        }

        public static string GameFilterTcpPorts
        {
            get
            {
                try
                {
                    if (!File.Exists(GameFlag)) return "1024-65535";
                    string[] lines = File.ReadAllLines(GameFlag);
                    foreach (var line in lines)
                    {
                        var t = line.Trim();
                        if (t.StartsWith("tcp=", StringComparison.OrdinalIgnoreCase))
                        {
                            string p = t.Substring(4).Trim();
                            if (!string.IsNullOrEmpty(p)) return p;
                        }
                    }
                }
                catch { }
                return "1024-65535";
            }
            set
            {
                SaveGameFilter(GameMode, value, GameFilterUdpPorts);
            }
        }

        public static string GameFilterUdpPorts
        {
            get
            {
                try
                {
                    if (!File.Exists(GameFlag)) return "1024-65535";
                    string[] lines = File.ReadAllLines(GameFlag);
                    foreach (var line in lines)
                    {
                        var t = line.Trim();
                        if (t.StartsWith("udp=", StringComparison.OrdinalIgnoreCase))
                        {
                            string p = t.Substring(4).Trim();
                            if (!string.IsNullOrEmpty(p)) return p;
                        }
                    }
                }
                catch { }
                return "1024-65535";
            }
            set
            {
                SaveGameFilter(GameMode, GameFilterTcpPorts, value);
            }
        }

        public static void SaveGameFilter(string mode, string tcpPorts, string udpPorts)
        {
            try
            {
                string m = string.IsNullOrEmpty(mode) ? "off" : mode.Trim().ToLowerInvariant();
                string tcp = string.IsNullOrEmpty(tcpPorts) ? "1024-65535" : tcpPorts.Trim();
                string udp = string.IsNullOrEmpty(udpPorts) ? "1024-65535" : udpPorts.Trim();
                if (m == "off")
                {
                    if (tcp == "1024-65535" && udp == "1024-65535")
                    {
                        if (File.Exists(GameFlag)) File.Delete(GameFlag);
                        return;
                    }
                }
                string dir = Path.GetDirectoryName(GameFlag);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(GameFlag, "mode=" + m + "\r\ntcp=" + tcp + "\r\nudp=" + udp + "\r\n");
            }
            catch { }
        }

        public static string GameModeLabel()
        {
            switch (GameMode)
            {
                case "all": return Loc.T("game.on.all");
                case "tcp": return Loc.T("game.on.tcp");
                case "udp": return Loc.T("game.on.udp");
                default: return Loc.T("game.off");
            }
        }

        static void GameValues(out string tcp, out string udp)
        {
            string customTcp = GameFilterTcpPorts;
            if (string.IsNullOrEmpty(customTcp)) customTcp = "1024-65535";
            string customUdp = GameFilterUdpPorts;
            if (string.IsNullOrEmpty(customUdp)) customUdp = "1024-65535";
            switch (GameMode)
            {
                case "all": tcp = customTcp; udp = customUdp; break;
                case "tcp": tcp = customTcp; udp = "12";      break;
                case "udp": tcp = "12";      udp = customUdp; break;
                default:    tcp = "12";      udp = "12";      break;
            }
        }

        // ---------- YouTube WS (zapret 2.0.0+: utils/youtube_ws.enabled) ----------
        public static string NormalizeYoutubeWsMode(string raw)
        {
            string m = (raw ?? "").Trim().ToLowerInvariant();
            if (m == "disabled" || m == "ws-fake" || m == "ws-disorder" || m == "ws-disorder2")
                return m;
            return "ws-disorder";
        }

        public static string YoutubeWsMode
        {
            get
            {
                try
                {
                    if (!File.Exists(YoutubeWsFlag)) return "ws-disorder";
                    foreach (var line in File.ReadAllLines(YoutubeWsFlag))
                    {
                        var t = line.Trim();
                        if (t.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))
                            return NormalizeYoutubeWsMode(t.Substring(5));
                    }
                }
                catch { }
                return "ws-disorder";
            }
            set
            {
                try
                {
                    string mode = NormalizeYoutubeWsMode(value);
                    string dir = Path.GetDirectoryName(YoutubeWsFlag);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    WriteFileAtomic(YoutubeWsFlag, "mode=" + mode + "\r\n");
                }
                catch { }
            }
        }

        static void YoutubeWsValues(out string options, out string profile)
        {
            string mode = YoutubeWsMode;
            if (mode == "disabled")
            {
                options = "";
                profile = "";
                return;
            }
            string actions, extra;
            switch (mode)
            {
                case "ws-fake":
                    actions = "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero";
                    extra = " --blob=gz:0x00000000";
                    break;
                case "ws-disorder2":
                    actions = "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero";
                    extra = "";
                    break;
                default:
                    actions = "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero";
                    extra = "";
                    break;
            }
            options = "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"" + LuaDir + "wssize-compensate.lua\" --lua-init=@\"" + LuaDir + "wssize-retry.lua\"" + extra;
            profile = "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 --lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 --payload=tls_client_hello " + actions + " --new";
        }

        // ---------- IPSet filter (loaded / none / any) ----------
        public const string IpsetSentinel = "203.0.113.113/32";

        public static string IpsetStatus()
        {
            try
            {
                if (!IpsetEnabled) return "none";
                if (!File.Exists(IpsetFile)) return "any";
                var lines = File.ReadAllLines(IpsetFile).Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#")).ToList();
                if (lines.Count == 0) return "any";
                if (lines.Any(l => l.Contains(IpsetSentinel))) return "none";
                return "loaded";
            }
            catch { return "any"; }
        }

        // Те же три состояния, что в service.bat: загруженный список, пустой
        // список (any) и служебная запись-заглушка (none). При переходе в none
        // оригинальный список сохраняется рядом, чтобы его можно было вернуть.
        public static void SetIpsetMode(string mode)
        {
            try
            {
                string backup = IpsetFile + ".backup";
                // Состояние файла, а не IpsetStatus(): при ipset_enabled=0 тот
                // отвечает «none», и выбор none/any затирал загруженный список
                // без резервной копии.
                string current = IpsetFileMode(IpsetFile);
                if (mode == "loaded")
                {
                    if (File.Exists(backup))
                    {
                        if (File.Exists(IpsetFile)) File.Delete(IpsetFile);
                        File.Move(backup, IpsetFile);
                    }
                    else if (current != "loaded")
                    {
                        // Раньше ветка молча не делала ничего, и пользователь
                        // считал список возвращённым, тогда как winws работал с пустым.
                        Warn(Loc.T("ipset.noBackup"));
                    }
                }
                else if (mode == "none")
                {
                    if (current == "loaded" && File.Exists(IpsetFile))
                    {
                        if (File.Exists(backup)) File.Delete(backup);
                        File.Move(IpsetFile, backup);
                    }
                    File.WriteAllText(IpsetFile, IpsetSentinel + Environment.NewLine);
                }
                else if (mode == "any")
                {
                    // Режим any стирал скачанный список без копии, вернуть
                    // loaded было невозможно. Сохраняем так же, как ветка none.
                    if (current == "loaded" && File.Exists(IpsetFile))
                    {
                        if (File.Exists(backup)) File.Delete(backup);
                        File.Move(IpsetFile, backup);
                    }
                    File.WriteAllText(IpsetFile, "");
                }
                IpsetEnabled = true;
            }
            catch (Exception ex) { Warn("SetIpsetMode: " + ex.Message); }
        }

        // IPSet — отдельная пользовательская настройка. Наличие файла не означает,
        // что пользователь хочет добавлять его к аргументам winws.
        public static bool IpsetEnabled
        {
            get { return GetBool("ipset_enabled", true); }
            set { SetBool("ipset_enabled", value); SaveConfig(); }
        }

        public static int IpsetCount()
        {
            try
            {
                if (!File.Exists(IpsetFile)) return 0;
                return File.ReadAllLines(IpsetFile).Count(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#"));
            }
            catch { return 0; }
        }

        public static string IpsetStatusLabel()
        {
            switch (IpsetStatus())
            {
                case "loaded": return string.Format(Loc.T("ipset.loaded"), IpsetCount());
                case "none": return Loc.T("ipset.none");
                default: return Loc.T("ipset.empty");
            }
        }

        // ---------- Пользовательские списки ----------
        public static void EnsureUserLists()
        {
            try
            {
                string p;
                p = Path.Combine(Lists, "ipset-exclude-user.txt");
                if (!File.Exists(p)) File.WriteAllText(p, IpsetSentinel + "\r\n");
                p = Path.Combine(Lists, "list-general-user.txt");
                if (!File.Exists(p)) File.WriteAllText(p, "# Never leave this file empty\r\ndomain.example.abc\r\n");
                p = Path.Combine(Lists, "list-exclude-user.txt");
                if (!File.Exists(p)) File.WriteAllText(p, "domain.example.abc\r\n");
            }
            catch { }
        }

        // ---------- Сборка аргументов winws / winws2 из .bat ----------
        public static string BuildArgs(string batFileName)
        {
            string exeName;
            return BuildArgs(batFileName, out exeName);
        }

        public static string BuildArgs(string batFileName, out string exeName)
        {
            exeName = null;
            string full = Path.Combine(Root, batFileName);
            string[] lines = File.ReadAllLines(full);

            int start = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase) >= 0) { start = i; exeName = "winws2.exe"; break; }
                if (lines[i].IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase) >= 0) { start = i; exeName = "winws.exe"; break; }
            }
            if (start < 0) throw new Exception(string.Format(Loc.T("strat.noWinws"), batFileName));

            var sb = new StringBuilder();
            bool cont = false;
            for (int i = start; i < lines.Length; i++)
            {
                string t = lines[i].TrimEnd();
                // Flowseal 2.x .bat files place blank lines after trailing ^ continuations.
                if (t.Trim().Length == 0)
                {
                    if (cont) continue;
                    break;
                }
                cont = t.EndsWith("^");
                if (cont) t = t.Substring(0, t.Length - 1);
                sb.Append(t).Append(' ');
                if (!cont) break;
            }
            string cmd = sb.ToString();

            int idx = cmd.IndexOf(exeName, StringComparison.OrdinalIgnoreCase);
            cmd = cmd.Substring(idx + exeName.Length);
            if (cmd.StartsWith("\"")) cmd = cmd.Substring(1);

            string tcp, udp; GameValues(out tcp, out udp);
            string ytOpts, ytProf; YoutubeWsValues(out ytOpts, out ytProf);
            cmd = cmd.Replace("%BIN%\"", Bin.TrimEnd('\\') + "\"")
                     .Replace("%LISTS%\"", Lists.TrimEnd('\\') + "\"")
                     .Replace("%LUA%\"", LuaDir.TrimEnd('\\') + "\"")
                     .Replace("%BIN%", Bin)
                     .Replace("%LISTS%", Lists)
                     .Replace("%LUA%", LuaDir)
                     .Replace("%GameFilterTCP%", tcp)
                     .Replace("%GameFilterUDP%", udp)
                     .Replace("%GameFilter%", GameMode == "udp" ? udp : tcp)
                     .Replace("%YoutubeWSOptions%", ytOpts)
                     .Replace("%YoutubeWSProfile%", ytProf);

            cmd = UnescapeCaret(cmd);
            if (!IpsetEnabled)
            {
                // В bat-файлах каждая группа правил разделена --new.
                // В первой группе правил (parts[0]) находятся глобальные фильтры драйвера (--wf-tcp / --wf-udp).
                // Удалять её целиком нельзя — удаляем только аргумент --ipset.
                // Последующие секции с --ipset убираются целиком, чтобы их десинк-фильтры не применились ко всему трафику.
                var parts = Regex.Split(cmd, @"\s+--new\s+");
                var kept = new List<string>();
                for (int i = 0; i < parts.Length; i++)
                {
                    var part = parts[i];
                    if (part.IndexOf("--ipset=", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (i == 0)
                        {
                            string cleaned = Regex.Replace(part, @"--ipset=(?:""[^""]*""|\S+)\s*", "");
                            kept.Add(cleaned.Trim());
                        }
                    }
                    else kept.Add(part);
                }
                cmd = string.Join(" --new ", kept.ToArray());
            }
            return cmd.Trim();
        }

        // cmd.exe разворачивает ^X -> X. Продолжения строк уже удалены выше.
        static string UnescapeCaret(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '^' && i + 1 < s.Length) { sb.Append(s[i + 1]); i++; }
                else if (c != '^') sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
