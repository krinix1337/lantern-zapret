using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Principal;

namespace ZapretStudio
{
    public class DiagItem
    {
        public string Name;
        public Sev Sev;      // Ok/Warn/Bad/Info
        public string Value; // краткий результат
    }

    static partial class Core
    {
        // Ссылки — единый источник в Endpoints (Core.Endpoints.cs).
        public static string VersionUrl { get { return Endpoints.ZapretVersionUrl; } }
        public static string ReleaseUrl { get { return Endpoints.ZapretReleaseUrl; } }
        public static string RepoUrl    { get { return Endpoints.ZapretRepo; } }
        public static string AppReleaseUrl { get { return Endpoints.AppReleaseUrl; } }

        public static bool IsAdmin()
        {
            try
            {
                var id = WindowsIdentity.GetCurrent();
                var pr = new WindowsPrincipal(id);
                return pr.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        // Перезапуск приложения с запросом прав администратора (UAC)
        public static bool RestartAsAdmin()
        {
            try
            {
                string exe;
                using (var cur = Process.GetCurrentProcess())
                    exe = cur.MainModule.FileName;

                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    // Новый экземпляр стартует раньше, чем этот отпустит мьютекс,
                    // поэтому он должен дождаться его, а не «огонить и забыть».
                    Arguments = "--tookover",
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                // Порядок важен: сначала освобождаем мьютекс, затем гасим окно.
                // ForceShutdown нужен, чтобы OnClosing не свернул окно в трей и
                // не отменил Shutdown().
                App.ForceShutdown = true;
                App.ReleaseMutexForRestart();
                System.Windows.Application.Current.Shutdown();
                return true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Пользователь нажал «Нет» в окне подтверждения контроля учетных записей (UAC)
                return false;
            }
            catch (Exception ex)
            {
                Fail("RestartAsAdmin: " + ex.Message);
                return false;
            }
        }

        // Иконка приложения, встроенная в exe (-win32icon). Кэшируется.
        static System.Drawing.Icon _appIcon;
        static bool _appIconTried;
        public static System.Drawing.Icon AppIcon()
        {
            if (_appIconTried) return _appIcon;
            _appIconTried = true;
            try
            {
                string exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                _appIcon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            }
            catch { _appIcon = null; }
            return _appIcon;
        }

        // Тот же значок как WPF ImageSource (для окна/панели задач). HIcon копируется
        // в BitmapSource, поэтому исходный Icon можно сразу освободить — не течёт.
        static System.Windows.Media.ImageSource _appIconSrc;
        static bool _appIconSrcTried;
        public static System.Windows.Media.ImageSource AppIconSource()
        {
            if (_appIconSrcTried) return _appIconSrc;
            _appIconSrcTried = true;
            try
            {
                string exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    if (ic == null) return null;
                    _appIconSrc = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        ic.Handle, System.Windows.Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                }
            }
            catch { _appIconSrc = null; }
            return _appIconSrc;
        }

        // Полная диагностика — реальные проверки окружения.
        public static List<DiagItem> RunDiagnostics()
        {
            var d = new List<DiagItem>();
            // Дорогие проверки вычисляем ОДИН раз: IsAdmin(), File.Exists(WinwsExe)
            // и HostsHasYouTube() раньше вызывались по два раза каждая.
            bool admin = IsAdmin();
            bool winwsFile = File.Exists(WinwsExe);
            bool hostsYt = HostsHasYouTube();

            d.Add(new DiagItem { Name = Loc.T("diag.n.admin"), Sev = admin ? Sev.Ok : Sev.Warn,
                Value = admin ? Loc.T("diag.v.adminYes") : Loc.T("diag.v.adminNo") });

            bool root = !string.IsNullOrEmpty(Root) && winwsFile;
            d.Add(new DiagItem { Name = Loc.T("diag.n.root"), Sev = root ? Sev.Ok : Sev.Err,
                Value = root ? Root : Loc.T("diag.v.notFound") });

            d.Add(new DiagItem { Name = Loc.T("diag.n.winws"), Sev = winwsFile ? Sev.Ok : Sev.Err,
                Value = winwsFile ? Loc.T("diag.v.present") : Loc.T("diag.v.absent") });

            bool wd = WinDivertFilePresent();
            d.Add(new DiagItem { Name = Loc.T("diag.n.wdFile"), Sev = wd ? Sev.Ok : Sev.Err,
                Value = wd ? Loc.T("diag.v.present") : Loc.T("diag.v.wdQuar") });

            bool wl = WinDivertLoadedCached();
            d.Add(new DiagItem { Name = Loc.T("diag.n.wdLoaded"), Sev = wl ? Sev.Ok : Sev.Info,
                Value = wl ? Loc.T("diag.v.loaded") : Loc.T("diag.v.wdNotLoaded") });

            bool run = IsWinwsRunning();
            d.Add(new DiagItem { Name = Loc.T("diag.n.winwsProc"), Sev = run ? Sev.Ok : Sev.Info,
                Value = run ? Loc.T("diag.v.running") : Loc.T("diag.v.stopped") });

            string ss = ServiceState();
            d.Add(new DiagItem { Name = Loc.T("diag.n.service"), Sev = ss == "running" ? Sev.Ok : Sev.Info,
                Value = ss == "running" ? Loc.T("diag.v.svcRunning") : ss == "stopped" ? Loc.T("diag.v.svcStopped") : Loc.T("diag.v.svcAbsent") });

            int strat = GetStrategyFiles().Count;
            d.Add(new DiagItem { Name = Loc.T("diag.n.strats"), Sev = strat > 0 ? Sev.Ok : Sev.Err,
                Value = strat > 0 ? string.Format(Loc.T("diag.v.stratCount"), strat) : Loc.T("diag.v.stratNone") });

            string gmLabel = GameModeLabel();
            bool gameInactiveDueToIpset = !IpsetEnabled && GameMode != "off";
            if (gameInactiveDueToIpset)
                d.Add(new DiagItem { Name = Loc.T("diag.n.gameFilter"), Sev = Sev.Warn, Value = gmLabel + " (" + Loc.T("filters.ipset.off.hidesGame") + ")" });
            else
                d.Add(new DiagItem { Name = Loc.T("diag.n.gameFilter"), Sev = Sev.Info, Value = gmLabel });
            d.Add(new DiagItem { Name = Loc.T("diag.n.ipset"), Sev = Sev.Info, Value = IpsetStatusLabel() });

            bool tgt = File.Exists(TargetsFile);
            d.Add(new DiagItem { Name = Loc.T("diag.n.targets"), Sev = tgt ? Sev.Ok : Sev.Warn,
                Value = tgt ? string.Format(Loc.T("diag.v.targetCount"), LoadTargets().Count) : Loc.T("diag.v.targetsAbsent") });

            d.Add(new DiagItem { Name = Loc.T("diag.n.hosts"), Sev = hostsYt ? Sev.Warn : Sev.Ok,
                Value = hostsYt ? Loc.T("diag.v.hostsFound") : Loc.T("diag.v.hostsClean") });

            d.Add(new DiagItem { Name = Loc.T("diag.n.localVer"), Sev = Sev.Info, Value = ZapretVersion() });

            // ---- Проверки, перенесённые из service.bat (раздел Diagnostics) ----
            AppendEnvironmentDiagnostics(d);
            return d;
        }

        // Служба установлена и работает?
        // Через ServiceController, а не разбором `sc query`, на русской
        // Windows метки локализованы, вывод идёт в CP866, и заодно не нужен
        // запуск внешнего процесса на каждую проверку.
        static bool ServiceRunningNamed(string name)
        {
            try
            {
                using (var sc = new System.ServiceProcess.ServiceController(name))
                {
                    var st = sc.Status;
                    return st == System.ServiceProcess.ServiceControllerStatus.Running
                        || st == System.ServiceProcess.ServiceControllerStatus.StartPending;
                }
            }
            catch { return false; }
        }

        static bool ProcessRunning(string imageWithoutExt)
        {
            try
            {
                var ps = System.Diagnostics.Process.GetProcessesByName(imageWithoutExt);
                foreach (var p in ps) p.Dispose();
                return ps.Length > 0;
            }
            catch { return false; }
        }

        // Блок проверок окружения из :service_diagnostics в service.bat.
        static void AppendEnvironmentDiagnostics(List<DiagItem> d)
        {
            // Base Filtering Engine — обязателен для работы zapret
            bool bfe = ServiceRunningNamed("BFE");
            d.Add(new DiagItem { Name = Loc.T("diag.n.bfe"), Sev = bfe ? Sev.Ok : Sev.Err,
                Value = bfe ? Loc.T("diag.v.bfeOk") : Loc.T("diag.v.bfeOff") });

            // Системный прокси
            bool proxy = false; string proxyAddr = null;
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (k != null)
                    {
                        var enable = k.GetValue("ProxyEnable");
                        proxy = enable is int && (int)enable == 1;
                        if (proxy) proxyAddr = Convert.ToString(k.GetValue("ProxyServer"));
                    }
                }
            }
            catch { }
            d.Add(new DiagItem { Name = Loc.T("diag.n.proxy"), Sev = proxy ? Sev.Warn : Sev.Ok,
                Value = proxy ? string.Format(Loc.T("diag.v.proxyOn"), proxyAddr ?? "?") : Loc.T("diag.v.proxyOff") });

            // TCP timestamps (winws использует их для fooling=ts)
            bool ts = TcpTimestampsEnabled();
            d.Add(new DiagItem { Name = Loc.T("diag.n.tcpTs"), Sev = ts ? Sev.Ok : Sev.Warn,
                Value = ts ? Loc.T("diag.v.on") : Loc.T("diag.v.off") });

            // Известные конфликты процессов/служб
            bool adguard = ProcessRunning("AdguardSvc");
            d.Add(new DiagItem { Name = Loc.T("diag.n.adguard"), Sev = adguard ? Sev.Err : Sev.Ok,
                Value = adguard ? Loc.T("diag.v.found") : Loc.T("diag.v.clean") });

            AddServiceConflict(d, "Killer", Loc.T("diag.n.killer"));
            AddServiceConflict(d, "Intel Connectivity", Loc.T("diag.n.intel"));   // Intel Connectivity Network Service
            AddCheckpointConflict(d);
            AddServiceConflict(d, "SmartByte", Loc.T("diag.n.smartbyte"));

            // VPN-службы (потенциальный конфликт)
            string vpn = VpnServicesList();
            d.Add(new DiagItem { Name = Loc.T("diag.n.vpn"), Sev = vpn != null ? Sev.Warn : Sev.Ok,
                Value = vpn != null ? string.Format(Loc.T("diag.v.vpnFound"), vpn) : Loc.T("diag.v.clean") });

            // Другие обходы, конфликтующие за WinDivert
            string conflicts = ConflictingBypasses();
            d.Add(new DiagItem { Name = Loc.T("diag.n.bypassConflict"), Sev = conflicts != null ? Sev.Err : Sev.Ok,
                Value = conflicts != null ? string.Format(Loc.T("diag.v.foundList"), conflicts) : Loc.T("diag.v.clean") });

            // WinDivert активен, а winws не запущен — «висячий» драйвер чужого обхода
            bool winwsRun = IsWinwsRunning();
            if (!winwsRun && WinDivertLoadedCached())
            {
                d.Add(new DiagItem { Name = Loc.T("diag.n.wdOrphan"), Sev = Sev.Warn,
                    Value = Loc.T("diag.v.wdOrphan") });
            }

            // Зашифрованный DNS настроен хотя бы на одном интерфейсе?
            bool dohIface = DohInterfaceConfigured();
            d.Add(new DiagItem { Name = Loc.T("diag.n.dohIface"), Sev = dohIface ? Sev.Ok : Sev.Info,
                Value = dohIface ? Loc.T("diag.v.on") : Loc.T("diag.v.dohHint") });

            // Исключение Windows Defender
            var defStatus = GetDefenderExclusionStatus();
            if (!defStatus.HasValue)
            {
                d.Add(new DiagItem { Name = Loc.T("settings.sec.antivirus"), Sev = Sev.Ok,
                    Value = Loc.T("settings.defender.disabled") });
            }
            else
            {
                bool defEx = defStatus.Value;
                d.Add(new DiagItem { Name = Loc.T("settings.sec.antivirus"), Sev = defEx ? Sev.Ok : Sev.Warn,
                    Value = defEx ? Loc.T("settings.defender.inList") : Loc.T("settings.defender.notIn") });
            }

            // Путь к папке приложения (кириллица и OneDrive могут ломать драйвер winws)
            string rootPath = Root ?? "";
            bool hasNonAscii = false;
            foreach (char ch in rootPath) { if (ch > 127) { hasNonAscii = true; break; } }
            if (hasNonAscii)
            {
                d.Add(new DiagItem { Name = Loc.T("diag.n.pathCyrillic"), Sev = Sev.Warn,
                    Value = Loc.T("diag.v.pathCyrillic") });
            }
            if (rootPath.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                d.Add(new DiagItem { Name = Loc.T("diag.n.pathOneDrive"), Sev = Sev.Warn,
                    Value = Loc.T("diag.v.pathOneDrive") });
            }
        }

        // Killer / SmartByte / Intel Connectivity: наличие службы по подстроке имени.
        static void AddServiceConflict(List<DiagItem> d, string substring, string title)
        {
            bool found = ServiceListContains(substring);
            d.Add(new DiagItem { Name = title, Sev = found ? Sev.Err : Sev.Ok,
                Value = found ? Loc.T("diag.v.found") : Loc.T("diag.v.clean") });
        }

        // Check Point: два характерных имени служб.
        static void AddCheckpointConflict(List<DiagItem> d)
        {
            bool found = ServiceListContains("TracSrvWrapper") || ServiceListContains("EPWD");
            d.Add(new DiagItem { Name = Loc.T("diag.n.checkpoint"), Sev = found ? Sev.Err : Sev.Ok,
                Value = found ? Loc.T("diag.v.found") : Loc.T("diag.v.clean") });
        }

        // Список служб берём через ServiceController, а не разбором
        // `sc query state= all`. Прежний код искал английскую метку
        // «SERVICE_NAME:», которой на русской Windows нет («Имя_службы:»),
        // вызов занимал до 20 секунд и на время запроса сбрасывал кэш в
        // DateTime.MinValue: второй поток шёл параллельно тем же путём.
        static string _svcListCache;
        static DateTime _svcListAt;
        static readonly object _svcListLock = new object();
        static bool ServiceListContains(string substring)
        {
            string list = ServiceList();
            return !string.IsNullOrEmpty(list)
                && list.IndexOf(substring, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string ServiceList()
        {
            lock (_svcListLock)
            {
                if (_svcListCache != null && (DateTime.Now - _svcListAt).TotalSeconds < 10)
                    return _svcListCache;
            }
            var sb = new System.Text.StringBuilder();
            try
            {
                foreach (var s in System.ServiceProcess.ServiceController.GetServices())
                {
                    try { sb.Append(s.ServiceName).Append('\n').Append(s.DisplayName).Append('\n'); }
                    catch { }
                    finally { s.Dispose(); }
                }
            }
            catch { }
            string o = sb.ToString();
            lock (_svcListLock) { _svcListCache = o; _svcListAt = DateTime.Now; }
            return o;
        }

        // Клиенты, которые могут конфликтовать с zapret, но не всегда содержат
        // «VPN» в имени службы/процесса. Список общий для служб и процессов:
        // WireGuard и Amnezia живут службами, V2RayTun/Incy — обычно процессами.
        static readonly string[] VpnMarkers =
        {
            "VPN", "HappService", "Happ", "Amnezia", "WireGuard",
            "V2Ray", "Xray", "Incy", "OpenVPN",
            "NordVPN", "ProtonVPN", "Proton VPN", "ExpressVPN", "Surfshark",
            "CyberGhost", "Mullvad", "TunnelBear", "Windscribe",
            "AdguardVpn", "Adguard VPN", "CloudflareWARP", "warp-svc",
            "Outline", "Shadowsocks", "Clash", "sing-box",
            "Hiddify", "Nekoray", "NekoBox", "Throne", "Karing", "Hysteria"
        };

        static bool LooksLikeVpn(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var marker in VpnMarkers)
                if (name.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static string VpnServicesList()
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var s in System.ServiceProcess.ServiceController.GetServices())
                {
                    try
                    {
                        string n = (s.ServiceName ?? "") + " " + (s.DisplayName ?? "");
                        if (LooksLikeVpn(n) && seen.Add(s.ServiceName))
                            names.Add(s.ServiceName);
                    }
                    catch { }
                    finally { s.Dispose(); }
                }
            }
            catch { }
            // Клиенты без службы (V2RayTun, Incy, Happ в портативном режиме)
            // иначе не попадали бы в предупреждение вообще.
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        string pn = p.ProcessName ?? "";
                        if (LooksLikeVpn(pn) && seen.Add(pn)) names.Add(pn);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return names.Count > 0 ? string.Join(", ", names.ToArray()) : null;
        }

        // GoodbyeDPI / другие winws-инстансы, конфликтующие за драйвер.
        // Существование службы проверяем через ServiceController. Поиск «STATE» в
        // выводе sc.exe не срабатывал на русской Windows («Состояние : 4 RUNNING»),
        // а основной реальный конфликт (GoodbyeDPI) это процесс, а не служба.
        static string ConflictingBypasses()
        {
            string[] names = { "GoodbyeDPI", "discordfix_zapret", "winws1", "winws2" };
            var found = new List<string>();
            foreach (var n in names)
            {
                try
                {
                    using (var sc = new System.ServiceProcess.ServiceController(n))
                    {
                        var st = sc.Status;   // InvalidOperationException, если службы нет
                        found.Add(n + " (" + st + ")");
                    }
                }
                catch { }
            }
            if (ProcessRunning("GoodbyeDPI") && !AnyStartsWith(found, "GoodbyeDPI"))
                found.Add("GoodbyeDPI (process)");
            // чужой winws из другой папки zapret держит тот же WinDivert
            try
            {
                foreach (var p in AllWinwsProcesses())
                {
                    try { if (!IsRootWinws(p)) found.Add(p.ProcessName + " (pid " + p.Id + ", foreign path)"); }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return found.Count > 0 ? string.Join(", ", found.ToArray()) : null;
        }

        static bool AnyStartsWith(List<string> items, string prefix)
        {
            foreach (var s in items)
                if (s != null && s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // netsh печатает «Метки времени RFC 1323 : allowed»: метка
        // локализована, а прежнее условие требовало подстроки «timestamp» и
        // «enabled», поэтому карточка вечно горела жёлтой при работающих метках.
        // Строку ищем по номеру RFC (он не локализуется), значение читаем как ASCII.
        static bool TcpTimestampsEnabled()
        {
            string o = CaptureUtf8("netsh", "interface tcp show global", 10000);
            foreach (var line in o.Split('\n'))
            {
                if (line.IndexOf("1323", StringComparison.Ordinal) < 0) continue;
                int colon = line.LastIndexOf(':');
                if (colon < 0) continue;
                string val = line.Substring(colon + 1).Trim().ToLowerInvariant();
                if (val.Length == 0) continue;
                // «disabled» — единственный вариант «выключено»; enabled/allowed работают
                return val != "disabled";
            }
            return false;
        }

        // DoH на интерфейсах: Dnscache\InterfaceSpecificParameters\*\*\DohFlags > 0
        static bool DohInterfaceConfigured()
        {
            try
            {
                using (var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters"))
                {
                    if (root == null) return false;
                    foreach (var iface in root.GetSubKeyNames())
                        using (var ik = root.OpenSubKey(iface))
                        {
                            if (ik == null) continue;
                            foreach (var sub in ik.GetSubKeyNames())
                                using (var sk = ik.OpenSubKey(sub))
                                {
                                    var v = sk != null ? sk.GetValue("DohFlags") : null;
                                    if (v is long && (long)v > 0) return true;
                                    if (v is int && (int)v > 0) return true;
                                }
                        }
                }
            }
            catch { }
            return false;
        }

        static string HostsPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts"); }
        }
        public static bool HostsHasYouTube()
        {
            try
            {
                if (!File.Exists(HostsPath)) return false;
                foreach (var l in File.ReadAllLines(HostsPath))
                {
                    string s = l.Trim();
                    if (s.StartsWith("#") || s.Length == 0) continue;
                    string low = s.ToLowerInvariant();
                    if (low.Contains("youtube.com") || low.Contains("youtu.be")) return true;
                }
            }
            catch { }
            return false;
        }

        public static string FetchLatestTag(string releaseApi, string fallbackReleasePage, string fallbackRawUrl = null)
        {
            // 1. Официальный GitHub API через общий кэш: один запрос на URL,
            //    ETag/304 и запасная копия при исчерпанном лимите.
            try
            {
                string json = FetchReleaseJson(releaseApi);
                if (!string.IsNullOrEmpty(json))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success)
                    {
                        string tag = m.Groups[1].Value.Trim().TrimStart('v', 'V');
                        if (!string.IsNullOrEmpty(tag)) return tag;
                    }
                }
            }
            catch { }

            // 2. Резервная попытка через HTTP 302 Location страницы latest-релиза (без лимитов GitHub API)
            try
            {
                if (!string.IsNullOrEmpty(fallbackReleasePage))
                {
                    var req = (HttpWebRequest)WebRequest.Create(fallbackReleasePage);
                    req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
                    req.AllowAutoRedirect = false;
                    req.Timeout = 8000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    {
                        string loc = resp.Headers["Location"];
                        if (!string.IsNullOrEmpty(loc))
                        {
                            int idx = loc.LastIndexOf('/');
                            if (idx >= 0 && idx < loc.Length - 1)
                            {
                                string tag = loc.Substring(idx + 1).Trim().TrimStart('v', 'V');
                                if (!string.IsNullOrEmpty(tag)) return tag;
                            }
                        }
                    }
                }
            }
            catch { }

            // 3. Резервный опрос через version.txt (если задан)
            if (!string.IsNullOrEmpty(fallbackRawUrl))
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(fallbackRawUrl);
                    req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
                    req.Timeout = 8000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var reader = new StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8))
                    {
                        string v = reader.ReadToEnd().Trim().TrimStart('v', 'V');
                        if (!string.IsNullOrEmpty(v)) return v;
                    }
                }
                catch { }
            }

            return null;
        }

        // ---- Обновления zapret: надёжный опрос через API + 302 + version.txt ----
        public static string CheckLatestVersion()
        {
            if (ZapretPrereleaseChannel)
            {
                string listJson = HttpGetJson(Endpoints.ZapretReleasesApi);
                string el = Endpoints.SelectZapretReleaseElement(listJson, true);
                if (!string.IsNullOrEmpty(el))
                {
                    string tag = Endpoints.ReleaseTag(el);
                    if (!string.IsNullOrEmpty(tag)) return tag;
                }
                if (Endpoints.IsPrereleaseTag(ZapretVersion()))
                    return null;
            }
            return FetchLatestTag(ZapretReleaseApi, "https://github.com/Flowseal/zapret-discord-youtube/releases/latest", VersionUrl);
        }

        // ---- Самообновление приложения (Lantern) ----
        public static string AppLatestVersion()
        {
            if (ZapretPrereleaseChannel)
            {
                string el = Endpoints.SelectReleaseElement(
                    HttpGetJson(Endpoints.AppReleasesApi), true, Endpoints.AppInstallerAsset);
                if (!string.IsNullOrEmpty(el))
                {
                    string tag = Endpoints.ReleaseTag(el);
                    if (!string.IsNullOrEmpty(tag)) return tag;
                }
                if (Endpoints.IsPrereleaseTag(AppVersion)) return null;
            }
            return FetchLatestTag(AppReleaseApi, Core.AppReleaseUrl);
        }

        public static void AppUpdateAssets(out string installerUrl, out string sha256Url)
        {
            installerUrl = null; sha256Url = null;
            string json = ZapretPrereleaseChannel
                ? Endpoints.SelectReleaseElement(HttpGetJson(Endpoints.AppReleasesApi), true, Endpoints.AppInstallerAsset)
                : FetchReleaseJson(AppReleaseApi);
            if (!string.IsNullOrEmpty(json))
            {
                installerUrl = Endpoints.ReleaseAssetUrl(json, Endpoints.AppInstallerAsset);
                sha256Url = Endpoints.ReleaseAssetUrl(json, Endpoints.AppInstallerSha256Asset);
            }

            if (string.IsNullOrEmpty(installerUrl) && !ZapretPrereleaseChannel)
            {
                installerUrl = Endpoints.AppInstallerLatestUrl;
                if (string.IsNullOrEmpty(sha256Url))
                    sha256Url = Endpoints.AppInstallerLatestUrl + ".sha256";
            }
        }

        // JSON последнего релиза из GitHub API или null.
        // Это единственный источник контрольных сумм чужих релизов: digest
        // публикуется на каждый ассет, отдельных SHA256SUMS-файлов там нет.
        //
        // Анонимный api.github.com даёт 60 запросов в час на IP, а приложение
        // проверяет три компонента плюс историю релизов. Поэтому:
        //  - свежий ответ живёт 10 минут в памяти и в LocalAppData;
        //  - повторный запрос идёт с If-None-Match и 304 не тратит лимит;
        //  - при 403/429/сети возвращается последняя удачная копия, а не ошибка.
        class ApiCacheEntry
        {
            public string Json;
            public string ETag;
            public DateTime FetchedUtc;
        }

        static readonly Dictionary<string, ApiCacheEntry> ApiCache =
            new Dictionary<string, ApiCacheEntry>(StringComparer.Ordinal);
        static readonly object ApiCacheLock = new object();
        static readonly TimeSpan ApiCacheFresh = TimeSpan.FromMinutes(10);
        public static string LastApiError { get; private set; }

        static string ApiCachePath(string url, string extension)
        {
            try
            {
                byte[] hash;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(url ?? ""));
                string key = BitConverter.ToString(hash).Replace("-", "").Substring(0, 24);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    AppName, "api-cache");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, key + extension);
            }
            catch { return null; }
        }

        static ApiCacheEntry LoadApiCache(string url)
        {
            try
            {
                string jsonFile = ApiCachePath(url, ".json");
                if (jsonFile == null || !File.Exists(jsonFile)) return null;
                string json = File.ReadAllText(jsonFile, System.Text.Encoding.UTF8);
                if (string.IsNullOrEmpty(json)) return null;
                string etagFile = ApiCachePath(url, ".etag");
                string etag = null;
                if (etagFile != null && File.Exists(etagFile))
                {
                    try { etag = File.ReadAllText(etagFile, System.Text.Encoding.UTF8).Trim(); } catch { }
                }
                return new ApiCacheEntry
                {
                    Json = json,
                    ETag = etag,
                    FetchedUtc = File.GetLastWriteTimeUtc(jsonFile)
                };
            }
            catch { return null; }
        }

        static void SaveApiCache(string url, ApiCacheEntry entry)
        {
            try
            {
                string jsonFile = ApiCachePath(url, ".json");
                if (jsonFile != null) File.WriteAllText(jsonFile, entry.Json, System.Text.Encoding.UTF8);
                string etagFile = ApiCachePath(url, ".etag");
                if (etagFile != null) File.WriteAllText(etagFile, entry.ETag ?? "", System.Text.Encoding.UTF8);
            }
            catch { }
        }

        static string DescribeApiError(HttpWebResponse response)
        {
            if (response == null) return Loc.T("updates.apiUnavailable");
            int code = (int)response.StatusCode;
            if (code == 403 || code == 429)
            {
                string reset = null;
                try { reset = response.Headers["X-RateLimit-Reset"]; } catch { }
                long seconds;
                if (!string.IsNullOrEmpty(reset) && long.TryParse(reset, out seconds) && seconds > 0)
                {
                    DateTime until = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                        .AddSeconds(seconds).ToLocalTime();
                    return string.Format(Loc.T("updates.apiLimitUntil"), until.ToString("HH:mm"));
                }
                return Loc.T("updates.apiLimit");
            }
            return string.Format(Loc.T("updates.apiHttp"), code);
        }

        public static string FetchReleaseJson(string releaseApi)
        {
            if (string.IsNullOrEmpty(releaseApi)) return null;

            ApiCacheEntry cached;
            lock (ApiCacheLock)
            {
                if (!ApiCache.TryGetValue(releaseApi, out cached))
                {
                    cached = LoadApiCache(releaseApi);
                    if (cached != null) ApiCache[releaseApi] = cached;
                }
            }
            if (cached != null && DateTime.UtcNow - cached.FetchedUtc < ApiCacheFresh)
            {
                LastApiError = null;
                return cached.Json;
            }

            try
            {
                var req = (HttpWebRequest)WebRequest.Create(releaseApi);
                req.UserAgent = "Lantern";
                req.Accept = "application/vnd.github+json";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (cached != null && !string.IsNullOrEmpty(cached.ETag))
                    req.Headers[HttpRequestHeader.IfNoneMatch] = cached.ETag;

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    // Некоторые версии .NET отдают 304 без исключения.
                    if (resp.StatusCode == HttpStatusCode.NotModified && cached != null)
                    {
                        cached.FetchedUtc = DateTime.UtcNow;
                        SaveApiCache(releaseApi, cached);
                        LastApiError = null;
                        return cached.Json;
                    }
                    using (var reader = new StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8))
                    {
                        string json = reader.ReadToEnd();
                        var entry = new ApiCacheEntry
                        {
                            Json = json,
                            ETag = resp.Headers["ETag"],
                            FetchedUtc = DateTime.UtcNow
                        };
                        lock (ApiCacheLock) ApiCache[releaseApi] = entry;
                        SaveApiCache(releaseApi, entry);
                        LastApiError = null;
                        return json;
                    }
                }
            }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                if (resp != null && resp.StatusCode == HttpStatusCode.NotModified && cached != null)
                {
                    cached.FetchedUtc = DateTime.UtcNow;
                    SaveApiCache(releaseApi, cached);
                    LastApiError = null;
                    return cached.Json;
                }
                string friendly = DescribeApiError(resp);
                LastApiError = friendly;
                if (cached != null)
                {
                    Warn("release api " + releaseApi + ": " + friendly + Loc.T("diag.usingCache"));
                    return cached.Json;
                }
                Warn("release api " + releaseApi + ": " + friendly);
                return null;
            }
            catch (Exception ex)
            {
                LastApiError = Loc.T("updates.apiUnavailable");
                if (cached != null)
                {
                    Warn("release api " + releaseApi + ": " + Short(ex.Message) + Loc.T("diag.usingCache"));
                    return cached.Json;
                }
                Warn("release api " + releaseApi + ": " + Short(ex.Message));
                return null;
            }
        }

        // Последние релизы для кнопки «Что обновлялось». null — API недоступен
        // (лимит запросов, блокировка), пустой список — релизов нет. UI обязан
        // различать эти два случая, а не показывать пустое окно.
        public static List<Endpoints.ReleaseInfo> FetchReleaseList(string releasesApi)
        {
            string json = FetchReleaseJson(releasesApi);
            if (string.IsNullOrEmpty(json)) return null;
            return Endpoints.Releases(json);
        }

        // Сверка файла с ожидаемой суммой. Ожидаемый хеш обязателен: без него
        // проверка невозможна, и вызывающий код должен решить, что делать сам.
        public static bool VerifySha256(string file, string expected, out string error)
        {
            error = null;
            string actual;
            try { actual = Sha256OfFile(file); }
            catch (Exception ex) { error = Short(ex.Message); return false; }
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                error = string.Format(Loc.T("dl.hashMismatch"), expected, actual);
                Warn(error);
                return false;
            }
            Info(Loc.T("dl.hashOk"));
            return true;
        }

        // Обратная совместимость: только адрес установщика.
        public static string AppInstallerUrl()
        {
            string url, sha;
            AppUpdateAssets(out url, out sha);
            return url;
        }

        // Ожидаемый SHA-256 из текста .sha256-файла ("<hex>" или "<hex>  <file>").
        public static string ParseSha256File(string content)
        {
            if (string.IsNullOrEmpty(content)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(content, "\\b([0-9A-Fa-f]{64})\\b");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Скачать установщик, при наличии опубликованного хеша — проверить и запустить.
        // Вызывать из фонового потока.
        public static bool SelfUpdate(string url, string sha256Url, System.Action<DlProgress> onProgress, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(url)) { error = Loc.T("mw.verFail"); return false; }
            try
            {
                Info(string.Format(Loc.T("appupd.source"), url));
                string file = Path.Combine(Path.GetTempPath(), "Lantern-Setup-" + Guid.NewGuid().ToString("N") + ".exe");
                if (!DownloadFile(url, file, onProgress, null)) { error = Loc.T("settings.app.dlFail"); return false; }

                string expected = null;
                if (!string.IsNullOrEmpty(sha256Url))
                {
                    try
                    {
                        using (var wc = new TimedWebClient { TimeoutMilliseconds = 10000 })
                        {
                            wc.Encoding = System.Text.Encoding.UTF8;
                            wc.Headers.Add("User-Agent", "Lantern");
                            expected = ParseSha256File(wc.DownloadString(sha256Url));
                        }
                    }
                    catch { }
                    if (string.IsNullOrEmpty(expected))
                    {
                        FailUpdate(file);
                        error = Loc.T("appupd.hashUnreadable");
                        return false;
                    }
                    string actual = Sha256OfFile(file);
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        FailUpdate(file);
                        Warn(Loc.T("appupd.hashMismatch"));
                        error = Loc.T("appupd.hashMismatch");
                        return false;
                    }
                    Info(Loc.T("appupd.hashOk"));
                }
                else
                {
                    // Релиз без опубликованной суммы — блокируем обновление,
                    // чтобы не запускать непроверенный установщик от администратора.
                    FailUpdate(file);
                    error = Loc.T("appupd.hashMissing");
                    return false;
                }

                Process.Start(new ProcessStartInfo { FileName = file, UseShellExecute = true });
                return true;
            }
            catch (Exception ex) { error = Short(ex.Message); return false; }
        }

        static void FailUpdate(string file)
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }

        public static string Sha256OfFile(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                var sb = new System.Text.StringBuilder();
                foreach (var b in sha.ComputeHash(fs)) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // Текст changelog из последнего релиза (body). Для показа после обновления.
        public static string AppReleaseNotes()
        {
            try
            {
                string json = ZapretPrereleaseChannel
                    ? Endpoints.SelectReleaseElement(HttpGetJson(Endpoints.AppReleasesApi), true, Endpoints.AppInstallerAsset)
                    : null;
                if (string.IsNullOrEmpty(json)) json = FetchReleaseJson(AppReleaseApi);
                if (!string.IsNullOrEmpty(json)) return Endpoints.ReleaseNotes(json);
            }
            catch { }
            return null;
        }

        // Запись итогов проверки файлов в журнал. Проверка идёт при старте и при
        // каждом открытии «Обновлений», и журнал заполнялся одной и той же парой
        // строк по пять раз подряд. Без force повтор того же набора проблем не
        // пишется; force — для явного нажатия «Проверить файлы».
        static string _lastIntegrityLog = "";
        static readonly object _integrityLogLock = new object();
        public static int LogIntegrity(List<string> zapret, List<string> tg, bool force)
        {
            var sb = new System.Text.StringBuilder();
            int n = 0;
            if (zapret != null) foreach (string s in zapret) { sb.Append("z:").Append(s).Append('\n'); n++; }
            if (tg != null) foreach (string s in tg) { sb.Append("t:").Append(s).Append('\n'); n++; }
            string key = sb.ToString();
            lock (_integrityLogLock)
            {
                bool same = key == _lastIntegrityLog;
                _lastIntegrityLog = key;
                if (same && !force) return -1;
            }
            if (zapret != null) foreach (string s in zapret) Warn(string.Format(Loc.T("integrity.zapret"), s));
            if (tg != null) foreach (string s in tg) Warn(string.Format(Loc.T("integrity.tg"), s));
            return n;
        }

        // Проверка обязательных файлов движка по манифесту SHA256SUMS.txt.
        // Пользовательские .bat, списки и настройки не считаются повреждением.
        public static List<string> EngineIntegrityIssues()
        {
            return EngineIntegrityIssuesAt(Root);
        }

        // Отдельная точка входа для самопроверки: можно проверить каталог без
        // манифеста, не трогая реальную папку zapret.
        internal static List<string> EngineIntegrityIssuesAt(string root)
        {
            var issues = new List<string>();
            if (string.IsNullOrEmpty(root))
            {
                issues.Add(string.Format(Loc.T("updates.integrity.missingFile"), "bin/winws.exe"));
                return issues;
            }

            bool expectV2 = ExpectsZapret2At(root);
            string manifest = Path.Combine(root, "SHA256SUMS.txt");
            var checkedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(manifest))
            {
                try
                {
                    string[] rawLines = File.ReadAllLines(manifest);
                    // Ignore leftover zapret-1 SHA256SUMS.txt after upgrading to winws2 (upstream no longer ships it).
                    bool staleV1Manifest = expectV2 && !ManifestMentionsWinws2(rawLines);
                    if (!staleV1Manifest)
                    foreach (string raw in rawLines)
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int sp = line.IndexOf(' ');
                        if (sp <= 0) continue;
                        string hash = line.Substring(0, sp).Trim().ToLowerInvariant();
                        string rel = line.Substring(sp).Trim().TrimStart('*').Trim();
                        if (rel.StartsWith("./")) rel = rel.Substring(2);
                        rel = rel.Replace('/', Path.DirectorySeparatorChar);
                        if (!rel.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                        string shown = rel.Replace(Path.DirectorySeparatorChar, '/');
                        checkedPaths.Add(rel);
                        string full = Path.Combine(root, rel);
                        if (!File.Exists(full))
                        {
                            issues.Add(string.Format(Loc.T("updates.integrity.missingFile"), shown));
                            continue;
                        }
                        try
                        {
                            string actual = Sha256OfFile(full);
                            if (!string.Equals(actual, hash, StringComparison.OrdinalIgnoreCase))
                                issues.Add(string.Format(Loc.T("updates.integrity.corruptFile"), shown));
                        }
                        catch (Exception ex)
                        {
                            issues.Add(string.Format(Loc.T("updates.integrity.unreadableFile"), shown, Short(ex.Message)));
                        }
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(string.Format(Loc.T("updates.integrity.manifestUnreadable"), Short(ex.Message)));
                }
            }
            // Flowseal не публикует SHA256SUMS.txt в релизах движка: архив
            // проверяется по digest GitHub при скачивании. Отсутствие манифеста —
            // не повреждение; ниже всё равно проверяются обязательные файлы bin/.
            // Сам манифест, если он когда-нибудь появится в поставке, сверяется выше.
            var reqList = new List<string>(expectV2
                ? new[]
                {
                    Path.Combine("bin", "winws2.exe"),
                    Path.Combine("bin", "cygwin1.dll"),
                    Path.Combine("bin", "WinDivert64.sys"),
                    Path.Combine("bin", "WinDivert.dll"),
                    Path.Combine("lua", "blobs.lua"),
                    Path.Combine("lua", "zapret-lib.lua"),
                    Path.Combine("lua", "zapret-antidpi.lua")
                }
                : new[]
                {
                    Path.Combine("bin", "winws.exe"),
                    Path.Combine("bin", "WinDivert64.sys"),
                    Path.Combine("bin", "WinDivert.dll")
                });
            if (expectV2)
            {
                bool needQuicUp, needWssize;
                DetectOptionalLuaRequirements(root, out needQuicUp, out needWssize);
                if (needQuicUp) reqList.Add(Path.Combine("lua", "quic-upgrade.lua"));
                if (needWssize)
                {
                    reqList.Add(Path.Combine("lua", "wssize-compensate.lua"));
                    reqList.Add(Path.Combine("lua", "wssize-retry.lua"));
                }
            }
            foreach (string rel in reqList)
            {
                if (checkedPaths.Contains(rel)) continue;
                if (File.Exists(Path.Combine(root, rel))) continue;
                issues.Add(string.Format(Loc.T("updates.integrity.missingFile"), rel.Replace(Path.DirectorySeparatorChar, '/')));
            }
            return issues;
        }

        static void DetectOptionalLuaRequirements(string root, out bool needQuicUp, out bool needWssize)
        {
            needQuicUp = false;
            needWssize = false;
            try
            {
                string svc = Path.Combine(root, "service.bat");
                if (File.Exists(svc))
                {
                    string stxt = File.ReadAllText(svc);
                    if (stxt.IndexOf("wssize-compensate.lua", StringComparison.OrdinalIgnoreCase) >= 0)
                        needWssize = true;
                }
                foreach (string bat in Directory.GetFiles(root, "general*.bat"))
                {
                    string txt = File.ReadAllText(bat);
                    if (txt.IndexOf("quic-upgrade.lua", StringComparison.OrdinalIgnoreCase) >= 0)
                        needQuicUp = true;
                    if (txt.IndexOf("%YoutubeWS", StringComparison.OrdinalIgnoreCase) >= 0)
                        needWssize = true;
                    if (needQuicUp && needWssize) break;
                }
            }
            catch { }
        }

        static bool ManifestMentionsWinws2(string[] lines)
        {
            if (lines == null) return false;
            foreach (string l in lines)
                if (l != null && l.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static bool ExpectsZapret2At(string root)
        {
            if (File.Exists(Path.Combine(root, "bin", "winws2.exe"))) return true;
            if (File.Exists(Path.Combine(root, "lua", "zapret-lib.lua"))) return true;
            try
            {
                foreach (string bat in Directory.GetFiles(root, "general*.bat"))
                {
                    string txt = File.ReadAllText(bat);
                    if (txt.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            catch { }
            return false;
        }

        // ---- Маскирование для диагностики (имя пользователя, пути, локальные IP) ----
        public static string Mask(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            // Сначала путь профиля (без учёта регистра — Windows так пишет пути по-
            // разному), потом имя пользователя. При прежнем порядке имя заменялось
            // первым, путь профиля портился и замена %USERPROFILE% не срабатывала.
            string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(prof))
                text = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(prof),
                    "%USERPROFILE%", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            // Имя — только отдельным словом: подстрочная замена при коротком имени
            // («Al», «max») портила обычные слова по всему тексту диагностики.
            string user = Environment.UserName;
            if (!string.IsNullOrEmpty(user))
                text = System.Text.RegularExpressions.Regex.Replace(text,
                    @"(?<![\p{L}\p{N}_])" + System.Text.RegularExpressions.Regex.Escape(user) + @"(?![\p{L}\p{N}_])", "USER",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            // приватные диапазоны IPv4 (RFC1918 + link-local + loopback); публичные
            // адреса вида 192.0.2.x или 172.32.x не маскируются.
            text = System.Text.RegularExpressions.Regex.Replace(text,
                @"\b(10\.\d{1,3}\.\d{1,3}\.\d{1,3}|192\.168\.\d{1,3}\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3}|169\.254\.\d{1,3}\.\d{1,3}|127\.\d{1,3}\.\d{1,3}\.\d{1,3})\b",
                "x.x.x.x");
            return text;
        }

        // ==================== Инструменты быстрого исправления и диагностики ====================

        // Очистка кэша Discord (устраняет бесконечное RTC Connecting при смене стратегий)
        public static int ClearDiscordCache()
        {
            string[] procNames = { "Discord", "DiscordCanary", "DiscordDevelopment", "DiscordPTB" };
            foreach (var pName in procNames)
            {
                try
                {
                    foreach (var p in Process.GetProcessesByName(pName))
                    {
                        try { p.Kill(); p.WaitForExit(2000); } catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }
            }

            int deletedFolders = 0;
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string[] discordVariants = { "discord", "discordcanary", "discordptb", "discorddevelopment" };
            string[] cacheSubDirs = { "Cache", "Code Cache", "GPUCache", "DawnCache" };

            foreach (var variant in discordVariants)
            {
                string baseDir = Path.Combine(appData, variant);
                if (Directory.Exists(baseDir))
                {
                    foreach (var sub in cacheSubDirs)
                    {
                        string target = Path.Combine(baseDir, sub);
                        if (Directory.Exists(target))
                        {
                            try { DeleteDirSafe(target); deletedFolders++; } catch { }
                        }
                    }
                }
            }
            return deletedFolders;
        }

        // Сброс и удаление зависшего драйвера WinDivert.
        // Раньше возвращал true безусловно: кнопка всегда рапортовала «успешно»,
        // даже когда драйвер оставался в памяти и требовал перезагрузки.
        public static bool ResetWinDivertDriver(out string error)
        {
            error = null;
            if (!TryBeginWinwsOperation())
            {
                error = Loc.T("mw.busy");
                Warn(error);
                return false;
            }
            try
            {
                if (IsWinwsRunning()) KillWinws();
                if (ServiceState() == "running") { StopService(); WaitServiceStopped(4000); }

                string err;
                Run("sc", "stop windivert", 5000, out err);
                Run("sc", "stop windivert14", 5000, out err);
                Run("net", "stop windivert", 5000, out err);

                Run("sc", "delete windivert", 5000, out err);
                Run("sc", "delete windivert14", 5000, out err);

                InvalidateWinDivertCache();
                if (WinDivertLoaded())
                {
                    error = Loc.T("check.diag.wdResetBusy");
                    Warn(error);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = Short(ex.Message);
                Fail("ResetWinDivertDriver: " + error);
                return false;
            }
            finally
            {
                EndWinwsOperation();
            }
        }

        // Принудительное включение TCP Timestamps (необходимо для fooling=ts)
        public static bool EnableTcpTimestamps()
        {
            try
            {
                string outStr = CaptureUtf8("netsh", "interface tcp set global timestamps=enabled", 8000);
                return outStr.IndexOf("Ok", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       outStr.IndexOf("ОК", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception ex)
            {
                Fail("EnableTcpTimestamps: " + ex.Message);
                return false;
            }
        }

        // Отключение системного прокси
        public static bool DisableSystemProxy()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                {
                    if (k != null)
                    {
                        k.SetValue("ProxyEnable", 0, Microsoft.Win32.RegistryValueKind.DWord);
                    }
                }
                // Без уведомления WinINet запущенные программы (браузеры, Telegram)
                // продолжали ходить через старый прокси до перезапуска.
                try
                {
                    InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
                    InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
                }
                catch { }
                return true;
            }
            catch (Exception ex)
            {
                Fail("DisableSystemProxy: " + ex.Message);
                return false;
            }
        }

        const int InternetOptionSettingsChanged = 39;
        const int InternetOptionRefresh = 37;
        [System.Runtime.InteropServices.DllImport("wininet.dll", SetLastError = true)]
        static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        // Проверка наличия службы zapret, зарегистрированной из другой папки
        public static string GetForeignServiceImagePath()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + ServiceName))
                {
                    if (k == null) return null;
                    var val = k.GetValue("ImagePath");
                    if (val == null) return null;
                    string imagePath = val.ToString();
                    if (string.IsNullOrEmpty(imagePath)) return null;

                    string normRoot = Path.GetFullPath(Root).TrimEnd('\\', '/');
                    // С разделителем на конце: иначе C:\zapret совпадал и с
                    // C:\zapret2\bin\winws.exe, и чужая служба считалась своей.
                    if (imagePath.IndexOf(normRoot + "\\", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        return imagePath;
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool TakeoverForeignService(string strategyFile)
        {
            // Сначала убеждаемся, что есть чем заменить службу, и только потом
            // её снимаем. Прежний порядок (RemoveService первой строкой) при
            // неверном имени файла оставлял систему без службы вообще: вызывающая
            // сторона передавала отображаемое имя без «.bat» («general (ALT)»),
            // InstallService падал на FileNotFoundException, а служба уже удалена.
            if (string.IsNullOrEmpty(strategyFile))
            {
                var files = GetStrategyFiles();
                if (files.Count == 0)
                {
                    Fail("Takeover: no strategy files in " + SafeRoot);
                    return false;
                }
                strategyFile = files[0];
            }
            else if (!File.Exists(Path.Combine(SafeRoot, strategyFile)))
            {
                // SafeRoot, а не Root: Root == null бросил бы ArgumentNullException
                Fail("Takeover: strategy file not found: " + strategyFile);
                return false;
            }
            RemoveService();
            return InstallService(strategyFile);
        }

        public static bool RemoveForeignService()
        {
            return RemoveService();
        }

        // Тест устойчивости к DPI Freeze (зависание потока после 16-20 пакетов)
        public static void RunDpiFreezeTest(Action<bool, string, int, long> callback)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var sw = Stopwatch.StartNew();
                // Главная страница YouTube — сотни килобайт и постоянный адрес.
                // Прежний URL содержал хеш сборки (/s/desktop/28dcbbff/...): такие
                // ссылки быстро протухают, и тест показывал «нет соединения» на 404.
                string targetUrl = "https://www.youtube.com/";
                int targetBytes = 65536; // 64 КБ
                int totalRead = 0;
                bool success = false;
                string detail = "";

                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(targetUrl);
                    req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
                    req.Timeout = 8000;
                    req.ReadWriteTimeout = 6000;
                    req.AddRange(0, targetBytes - 1);

                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var stream = resp.GetResponseStream())
                    {
                        byte[] buf = new byte[4096];
                        int r;
                        while ((r = stream.Read(buf, 0, buf.Length)) > 0)
                        {
                            totalRead += r;
                            if (totalRead >= targetBytes) break;
                        }
                    }

                    if (totalRead >= 32768)
                    {
                        success = true;
                        detail = string.Format(Loc.T("check.diag.dpiFreezeOkDetail"), totalRead / 1024, sw.ElapsedMilliseconds);
                    }
                    else
                    {
                        detail = string.Format(Loc.T("check.diag.dpiFreezeStallDetail"), totalRead / 1024);
                    }
                }
                catch (WebException wex)
                {
                    if (totalRead > 0)
                    {
                        detail = string.Format(Loc.T("check.diag.dpiFreezeDetectedDetail"), totalRead / 1024, wex.Status);
                    }
                    else
                    {
                        // HTTP-ошибка (ответ сервера есть) — это не «нет соединения»:
                        // показываем код ответа, а не WebExceptionStatus.ProtocolError.
                        var hr = wex.Response as HttpWebResponse;
                        string why = hr != null ? "HTTP " + (int)hr.StatusCode : wex.Status.ToString();
                        detail = string.Format(Loc.T("check.diag.dpiFreezeNoConn"), why);
                    }
                }
                catch (Exception ex)
                {
                    detail = ex.Message;
                }
                finally
                {
                    sw.Stop();
                    if (callback != null) callback(success, detail, totalRead, sw.ElapsedMilliseconds);
                }
            });
        }

        // Сброс до заводских настроек
        public static void FactoryReset()
        {
            string err;
            FactoryReset(out err);
        }

        public static bool FactoryReset(out string error)
        {
            error = null;
            // Сброс останавливает службу и winws — держим общую блокировку, как
            // все остальные операции с winws (иначе он рвал массовую проверку).
            if (!TryBeginWinwsOperation()) { error = Loc.T("mw.busy"); return false; }
            try
            {
                if (ServiceState() == "running")
                {
                    StopService();
                    WaitServiceStopped(8000);
                }
                KillWinws();
                if (TgProxyRunning()) TgProxyStop();
                // Автозапуск — тоже настройка: после сброса задача планировщика и
                // запись TG в Run продолжали запускать приложение и прокси, хотя
                // в «чистом» конфиге они выключены.
                try { if (AppAutostartEnabled()) SetAppAutostart(false); } catch { }
                try { if (TgAutostartEnabled()) SetTgAutostart(false); } catch { }

                string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gui-config.ini");
                string utilsCfg = !string.IsNullOrEmpty(Root) ? Path.Combine(Root, "utils", "gui-config.ini") : null;
                try { if (File.Exists(local)) File.Delete(local); } catch (Exception ex) { error = ex.Message; }
                try { if (utilsCfg != null && File.Exists(utilsCfg)) File.Delete(utilsCfg); } catch (Exception ex) { if (error == null) error = ex.Message; }

                lock (_cfgLock)
                {
                    _cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                lock (Log) { Log.Clear(); }
                // Тему применяет вызывающая сторона в UI-потоке (как при первом
                // запуске — по теме Windows): сам сброс идёт в фоновом потоке.
                return error == null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Fail("FactoryReset: " + ex.Message);
                return false;
            }
            finally { EndWinwsOperation(); }
        }
    }
}
