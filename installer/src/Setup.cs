// Install and uninstall. Everything the installer adds, moves aside or changes is written to
// Flato3D_install.json next to the game exe, so uninstalling puts the folder back as it was.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Flato3D
{
    class Options
    {
        public string Output = "auto";   // auto (SR display) | sbs | tab
        public double Separation = 25;
        public bool SeparationChanged;
        public int? CacheSS, PixelFilter; // null keeps profile or installed values
        public bool Upscale;             // [Display] upscale: the game renders at a lower resolution, shown at the native one
    }

    static class Setup
    {
        public const string ManifestName = "Flato3D_install.json", BackupDir = "Flato3D_backup";

        // graphics DLLs a game folder may already hold from another tool (geo-11, dgVoodoo, ReShade, ...)
        static readonly string[] Conflicts = { "opengl32.dll", "version.dll", "d3d8.dll", "d3d9.dll", "ddraw.dll", "d3d10.dll", "d3d10_1.dll",
                                               "d3d10core.dll", "d3d11.dll", "dxgi.dll", "nvapi64.dll", "nvapi.dll" };

        // OGL3D for ordinary 3D games (no [Flat] section, not installed here): a Geo Gaming Hub install
        public static bool PlainStereo(string exeDir)
        {
            if (exeDir == null || File.Exists(Path.Combine(exeDir, ManifestName))) return false;
            string gl = Path.Combine(exeDir, "opengl32.dll"), ini = Path.Combine(exeDir, "OGL3D.ini");
            return File.Exists(gl) && Pe.HasAscii(gl, "OGL3D") &&
                   !(File.Exists(ini) && Regex.IsMatch(File.ReadAllText(ini), @"^\[Flat\]", RegexOptions.Multiline));
        }

        public static string Status(string exeDir)
        {
            if (exeDir == null) return "";
            var man = LoadManifest(exeDir);
            if (man != null)
            {
                if (LoaderBlocked(exeDir))
                    return L.T("설치됨 (version.dll 없음: 백신이 막았을 수 있음)", "installed (version.dll missing: an antivirus may have blocked it)");
                return L.T("설치됨", "installed");
            }
            string gl = Path.Combine(exeDir, "opengl32.dll");
            if (File.Exists(gl) && Pe.HasAscii(gl, "OGL3D"))
            {
                string ini = Path.Combine(exeDir, "OGL3D.ini");
                bool flat = File.Exists(ini) && Regex.IsMatch(File.ReadAllText(ini), @"^\[Flat\]", RegexOptions.Multiline);
                return flat ? L.T("수동 설치 (기록 없음)", "manual install (no record)") : L.T("OGL3D (3D 게임용)", "OGL3D (for 3D games)");
            }
            return "";
        }

        // The installed loader is gone or unreadable: an antivirus quarantined or blocked it.
        public static bool LoaderBlocked(string exeDir)
        {
            var man = exeDir == null ? null : LoadManifest(exeDir);
            bool loader = Json.Arr(man, "added").Any(a => string.Equals((string)a, "version.dll", StringComparison.OrdinalIgnoreCase));
            return loader && !Defender.Readable(Path.Combine(exeDir, "version.dll"));
        }

        // Flato3D set up by hand (before the installer): OGL3D with a [Flat] section but no install record.
        public static bool ManualInstall(string exeDir)
        {
            return exeDir != null && LoadManifest(exeDir) == null && Status(exeDir) == L.T("수동 설치 (기록 없음)", "manual install (no record)");
        }

        // Files the route puts next to the exe: (source, name).
        static List<KeyValuePair<string, string>> Files(string route, string arch, HashSet<string> imports)
        {
            var f = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (src, name) =>
            {
                if (src == null || !File.Exists(src)) throw new Exception(L.T("설치 파일이 없습니다: ", "missing payload file: ") + (src ?? name));
                f.Add(new KeyValuePair<string, string>(src, name));
            };
            add(Payload.OpenGl32(arch), "opengl32.dll");
            if (route == Route.OpenGL) return f;
            add(Payload.Loader(arch), "version.dll");
            if (route == Route.D3D9)
            {
                string w = Payload.WineD3D(arch, false);
                add(w == null ? null : Path.Combine(w, "wined3d.dll"), "wined3d.dll");
                add(w == null ? null : Path.Combine(w, "d3d9.dll"), "d3d9.dll");
                if (imports.Contains("d3d8.dll")) add(Path.Combine(w, "d3d8.dll"), "d3d8.dll");
                if (imports.Contains("ddraw.dll")) add(Path.Combine(w, "ddraw.dll"), "ddraw.dll");
            }
            else
            {
                // renamed copies: the NVIDIA OpenGL driver presents through the system d3d11/dxgi and must not
                // pick up WineD3D's; the loader sends the game to w3d11.dll / wxgi.dll
                string w = Payload.WineD3D(arch, true);
                foreach (string n in new[] { "wined3d.dll", "w3d11.dll", "wxgi.dll", "w3d10core.dll" })
                    if (w != null && File.Exists(Path.Combine(w, n))) add(Path.Combine(w, n), n);
                    else if (n != "w3d10core.dll") add(null, n);
                // Direct3D 10 games load these by their own names (their imports point at the renamed copies)
                foreach (string n in new[] { "d3d10.dll", "d3d10_1.dll" })
                    if (imports.Contains(n)) add(w == null ? null : Path.Combine(w, n), n);
            }
            return f;
        }

        // Loader shims we build (loader\bin\<arch>\shim\<name>), in order of preference.
        static readonly string[] ShimNames = { "winmm.dll" };

        // The loader (version.dll) only runs if something imports it while the game starts: the exe, or a DLL
        // from the game folder that the exe imports (SDL2.dll, UnityPlayer.dll). Otherwise a shim named after a
        // DLL the exe imports loads it (Braid, Anniversary Edition). Without a fitting shim, a DLL deeper in the
        // game folder may still import it (Samorost 2: Adobe AIR\...\Adobe AIR.dll). null: no shim needed;
        // "": none fits and nothing imports the loader.
        public static string ShimFor(string dir, HashSet<string> imports)
        {
            if (imports.Contains("version.dll")) return null;
            foreach (string n in imports)
            {
                string f = Path.Combine(dir, n);
                if (!ShimNames.Contains(n) && File.Exists(f) && Pe.Imports(f).Contains("version.dll")) return null;
            }
            foreach (string n in ShimNames)
                if (imports.Contains(n)) return n;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories).Take(400))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (n != "version.dll" && !ShimNames.Contains(n) && Pe.Imports(f).Contains("version.dll")) return null;
                }
            }
            catch { }
            return "";
        }

        // A file this runtime put there (any build of it): replaced without a backup.
        static bool Ours(string file, string payloadSrc)
        {
            if (payloadSrc != null && File.Exists(payloadSrc) && new FileInfo(file).Length == new FileInfo(payloadSrc).Length &&
                File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(payloadSrc))) return true;
            string n = Path.GetFileName(file).ToLowerInvariant();
            if (n == "opengl32.dll") return Pe.HasAscii(file, "OGL3D");
            if (n == "version.dll") return Pe.HasAscii(file, "Flato3D loader");
            if (ShimNames.Contains(n)) return Pe.HasAscii(file, "Flato3D loader shim");
            if (n.StartsWith("w") || n == "wined3d.dll" || n == "d3d9.dll" || n == "d3d8.dll" || n == "ddraw.dll") return Pe.HasAscii(file, "wined3d");
            return false;
        }

        public static string Install(Game g, string exe, string route, Options o)
        {
            var log = new StringBuilder();
            if (route == Route.None) throw new Exception(L.T("이 게임은 이 방법으로 3D를 할 수 없습니다.", "This game cannot be done this way."));
            string dir = Path.GetDirectoryName(exe), arch = Pe.Arch(exe);
            if (arch == null) throw new Exception(L.T("exe의 32/64비트를 읽지 못했습니다.", "Could not read whether the exe is 32- or 64-bit."));
            var imports = Pe.Imports(exe);
            var man = LoadManifest(dir) ?? new Dictionary<string, object>();
            var added = new List<object>(Json.Arr(man, "added"));
            var backups = new List<object>(Json.Arr(man, "backups"));
            var regs = new List<object>(Json.Arr(man, "registry"));
            var files = Files(route, arch, imports);
            if (route != Route.OpenGL)
            {
                string shim = ShimFor(dir, imports);
                if (shim == "")
                    log.AppendLine(L.T("경고: 이 게임은 version.dll을 가져오지 않고 맞는 중계 DLL도 없어, 로더가 로드되지 않을 수 있습니다.",
                                       "Warning: this game imports no version.dll and no loader shim fits, so the loader may not load."));
                else if (shim != null)
                {
                    string f = Path.Combine(dir, shim), src = Payload.Shim(arch, shim);
                    bool listed = added.Any(a => string.Equals((string)a, shim, StringComparison.OrdinalIgnoreCase));
                    if (File.Exists(f) && !listed && !Ours(f, src))
                        log.AppendLine(L.T("경고: 다른 도구의 " + shim + "가 있어 그대로 둡니다. 로더가 로드되지 않을 수 있습니다.",
                                           "Warning: another tool's " + shim + " is there and stays; the loader may not load."));
                    else if (src == null)
                        throw new Exception(L.T("설치 파일이 없습니다: ", "missing payload file: ") + "loader\\" + arch + "\\shim\\" + shim);
                    else
                        files.Add(new KeyValuePair<string, string>(src, shim));
                }
            }

            // other tools' graphics DLLs go aside first
            string bdir = Path.Combine(dir, BackupDir);
            foreach (string n in Conflicts)
            {
                string f = Path.Combine(dir, n);
                if (!File.Exists(f)) continue;
                var mine = files.FirstOrDefault(x => string.Equals(x.Value, n, StringComparison.OrdinalIgnoreCase));
                bool listed = added.Any(a => string.Equals((string)a, n, StringComparison.OrdinalIgnoreCase));
                if (listed || Ours(f, mine.Key)) continue;
                Directory.CreateDirectory(bdir);
                string b = Path.Combine(bdir, n);
                if (File.Exists(b)) File.Delete(f);   // the first backup is the original
                else File.Move(f, b);
                backups.Add(n);
                log.AppendLine(L.T("다른 도구의 파일을 옮김: ", "moved another tool's file aside: ") + n + " -> " + BackupDir + "\\");
            }
            foreach (var kv in files)
            {
                File.Copy(kv.Key, Path.Combine(dir, kv.Value), true);
                if (!added.Any(a => string.Equals((string)a, kv.Value, StringComparison.OrdinalIgnoreCase))) added.Add(kv.Value);
                log.AppendLine(L.T("복사: ", "copied: ") + kv.Value + " (" + arch + ")");
            }

            // OGL3D.ini: keep in-game edits on reinstallation unless overridden in the installer.
            string ini = Path.Combine(dir, "OGL3D.ini");
            // (or one with a [Flat] section: a Flato3D setup made by hand before the installer)
            bool keep = File.Exists(ini) && (added.Any(a => string.Equals((string)a, "OGL3D.ini", StringComparison.OrdinalIgnoreCase)) ||
                                             Regex.IsMatch(File.ReadAllText(ini, Encoding.UTF8), @"^\[Flat\]", RegexOptions.Multiline));
            string text = keep ? File.ReadAllText(ini, Encoding.UTF8) : File.ReadAllText(Payload.IniTemplate(), Encoding.UTF8);
            // Resolve saved values against the previous profile before writing new profile markers to the INI.
            var before = Json.Obj(man, "profile_ini");
            text = ApplyPixels(text, o, keep, Json.Obj(Json.Obj(g.Profile, "ini"), "Flat"), Json.Obj(before, "Flat"));
            if (keep && !added.Any(a => string.Equals((string)a, "OGL3D.ini", StringComparison.OrdinalIgnoreCase))) added.Add("OGL3D.ini");
            if (!keep)
            {
                text = IniSet(text, "Flat", "enable", "1");
                text = IniSet(text, "Flat", "rule", DefaultRule(g));
                text = IniSet(text, "Flat", "depth_screen", "0.3");
                if (route != Route.OpenGL) text = IniSet(text, "Display", "swap_interval", "1");
                if (Library.IsUnity(exe))
                {
                    // Unity draws each parallax plane separately (often from one atlas): a layer per draw,
                    // with more of the depth range for the far layers (Huntdown); its passes (2D lights) set
                    // the viewport between draws, so the AGS rule "later batches are UI" would keep the whole
                    // scene at the screen (Blade Assault)
                    text = IniSet(text, "Flat", "group", "draw");
                    text = IniSet(text, "Flat", "order_curve", "0.5");
                    text = IniSet(text, "Flat", "screen_batch", "0");
                }
                foreach (var sec in Json.Obj(g.Profile, "ini") ?? new Dictionary<string, object>())
                    foreach (var kv in (Dictionary<string, object>)sec.Value)
                        if (!PixelOption(sec.Key, kv.Key))
                            text = IniSet(text, sec.Key, kv.Key, Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
                if (File.Exists(ini) && !backups.Contains("OGL3D.ini"))
                {
                    Directory.CreateDirectory(bdir);
                    File.Move(ini, Path.Combine(bdir, "OGL3D.ini"));
                    backups.Add("OGL3D.ini");
                }
                added.Add("OGL3D.ini");
            }
            else
            {
                // a kept OGL3D.ini still gets what the profile changed since it was installed (a game moved to
                // another depth method); values the user tunes in game and saves with Ctrl+F7 stay, unless the
                // profile itself changed them. No record of the profile (installed before 0.2.2): those stay.
                foreach (var sec in Json.Obj(g.Profile, "ini") ?? new Dictionary<string, object>())
                    foreach (var kv in (Dictionary<string, object>)sec.Value)
                    {
                        string v = Convert.ToString(kv.Value, CultureInfo.InvariantCulture), k = sec.Key + "." + kv.Key;
                        bool tuned = k == "Stereo.separation" || k == "Stereo.convergence" || k == "Flat.depth_screen";
                        var oldSec = Json.Obj(before, sec.Key);
                        object old = oldSec != null && oldSec.ContainsKey(kv.Key) ? oldSec[kv.Key] : null;
                        if (k == "Stereo.output" || PixelOption(sec.Key, kv.Key)) continue;   // resolved below
                        if (before == null ? tuned : old != null && Convert.ToString(old, CultureInfo.InvariantCulture) == v) continue;
                        text = IniSet(text, sec.Key, kv.Key, v);
                        log.AppendLine(L.T("프로필 변경 반영: ", "profile change applied: ") + "[" + sec.Key + "] " + kv.Key + " = " + v);
                    }
            }
            if (Json.Obj(g.Profile, "ini") != null) man["profile_ini"] = Json.Obj(g.Profile, "ini");
            text = ApplyOptions(text, o, keep);
            File.WriteAllText(ini, text, new UTF8Encoding(true));
            log.AppendLine((keep ? L.T("OGL3D.ini 갱신: ", "updated OGL3D.ini: ") : L.T("OGL3D.ini 작성: ", "wrote OGL3D.ini: ")) +
                           "output = " + o.Output + ", upscale = " + (o.Upscale ? "1" : "0"));

            // the game's own settings file (AGS: acsetup.cfg driver=OGL, render_at_screenres=1); the old values
            // are kept in the manifest, so uninstalling puts them back
            var cfgs = new List<object>(Json.Arr(man, "game_config"));
            foreach (var c in GameConfig(g, dir))
            {
                string f = Path.Combine(dir, Json.Str(c, "file")), sec = Json.Str(c, "section"), key = Json.Str(c, "key"), val = Json.Str(c, "value");
                if (!File.Exists(f)) continue;
                string t = File.ReadAllText(f, Encoding.UTF8), old = IniGet(t, sec, key);
                if (old == val) continue;
                if (!cfgs.Any(x => Json.Str((Dictionary<string, object>)x, "file") == Json.Str(c, "file") && Json.Str((Dictionary<string, object>)x, "section") == sec && Json.Str((Dictionary<string, object>)x, "key") == key))
                    cfgs.Add(new Dictionary<string, object> { { "file", Json.Str(c, "file") }, { "section", sec }, { "key", key }, { "old", old } });
                File.WriteAllText(f, CfgSet(t, sec, key, val), new UTF8Encoding(false));
                log.AppendLine(L.T("게임 설정: ", "game setting: ") + Json.Str(c, "file") + " [" + sec + "] " + key + " = " + val);
            }

            foreach (var r in Json.Arr(g.Profile, "registry"))
            {
                var e = (Dictionary<string, object>)r;
                string key = Json.Str(e, "key"), name = Json.Str(e, "name");
                if (key == null || !key.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) || regs.Any(x => Json.Str((Dictionary<string, object>)x, "key") == key && Json.Str((Dictionary<string, object>)x, "name") == name)) continue;
                using (var k = Registry.CurrentUser.CreateSubKey(key.Substring(5)))
                {
                    object old = k.GetValue(name);
                    regs.Add(new Dictionary<string, object> { { "key", key }, { "name", name }, { "old", old == null ? null : Convert.ToString(old, CultureInfo.InvariantCulture) } });
                    k.SetValue(name, Convert.ToInt32(Json.Str(e, "value"), CultureInfo.InvariantCulture), RegistryValueKind.DWord);
                }
                log.AppendLine(L.T("레지스트리: ", "registry: ") + key + " " + name + " = " + Json.Str(e, "value"));
            }

            // WineD3D reads the video memory size from the NVIDIA driver only. On other GPUs (AMD Radeon, Intel) it
            // falls back to a small guess, refuses textures with "Out of adapter memory" once a game has loaded
            // that much, and the game crashes on the missing texture (Guns, Gore & Cannoli on a Radeon RX 7600M XT).
            // "VideoMemorySize" (MB, a string) tells it the size.
            string memKey = @"HKCU\Software\Wine\AppDefaults\" + Path.GetFileName(exe) + @"\Direct3D";
            const string memName = "VideoMemorySize";
            if (route != Route.OpenGL && Gpu.Known && !Gpu.Nvidia && !regs.Any(x => Json.Str((Dictionary<string, object>)x, "key") == memKey && Json.Str((Dictionary<string, object>)x, "name") == memName))
                using (var k = Registry.CurrentUser.CreateSubKey(memKey.Substring(5)))
                {
                    object old = k.GetValue(memName);
                    regs.Add(new Dictionary<string, object> { { "key", memKey }, { "name", memName }, { "type", "sz" }, { "old", old as string } });
                    k.SetValue(memName, "4096", RegistryValueKind.String);
                    log.AppendLine(L.T("WineD3D 비디오 메모리: 4096 MB로 지정 (NVIDIA가 아닌 GPU에서는 WineD3D가 크기를 알지 못함)",
                                       "WineD3D video memory: set to 4096 MB (WineD3D cannot read the size on GPUs other than NVIDIA)"));
                }

            // laptops with an NVIDIA GPU next to another one: the game runs on the NVIDIA GPU (Windows graphics
            // setting "high performance"), the only GPU Flato3D is supported on
            const string gpuKey = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";
            if (!AppInfo.IntelArc && Gpu.Hybrid && !regs.Any(x => Json.Str((Dictionary<string, object>)x, "key") == gpuKey && Json.Str((Dictionary<string, object>)x, "name") == exe))
                using (var k = Registry.CurrentUser.CreateSubKey(gpuKey.Substring(5)))
                {
                    object old = k.GetValue(exe);
                    regs.Add(new Dictionary<string, object> { { "key", gpuKey }, { "name", exe }, { "type", "sz" }, { "old", old as string } });
                    k.SetValue(exe, "GpuPreference=2;", RegistryValueKind.String);
                    log.AppendLine(L.T("그래픽 설정: 이 게임은 NVIDIA GPU(고성능)로 실행", "graphics setting: this game runs on the NVIDIA GPU (high performance)"));
                }
            if (Gpu.Mismatch) log.AppendLine(Gpu.Warning());

            // Intel Arc (3D One): the AstraDepth3D app weaves the game's side-by-side picture when the exe is in its list
            if (AppInfo.IntelArc)
            {
                if (!Astra.Installed)
                    log.AppendLine(L.T("AstraDepth3D가 없습니다: 3D One이 아니면 좌우 SBS 화면을 다른 3D 디스플레이 프로그램으로 보세요.",
                                       "AstraDepth3D not found: on a PC other than the 3D One, show the side-by-side picture with another 3D display program."));
                else
                {
                    string why;
                    if (Astra.Register(exe, out why))
                    {
                        man["astradepth3d"] = Astra.EntryPath(exe);
                        log.AppendLine(L.T("AstraDepth3D 목록에 등록 (좌우 SBS 게임): ", "registered with AstraDepth3D (side-by-side game): ") + Astra.EntryPath(exe));
                        if (Astra.Running)
                            log.AppendLine(L.T("AstraDepth3D는 켜질 때만 목록을 읽습니다: 게임을 하기 전에 AstraDepth3D를 다시 시작하세요(설치기의 [AstraDepth3D 재시작]).",
                                               "AstraDepth3D reads the list only when it starts: restart it before playing ([Restart AstraDepth3D] in the installer)."));
                    }
                    else
                        log.AppendLine(L.T("경고: AstraDepth3D 목록(gamelist.json)에 등록하지 못했습니다(" + why + "). 게임이 SBS로 엮이지 않습니다. [설치]를 다시 누르고 관리자 권한을 허용하세요.",
                                           "Warning: could not register with AstraDepth3D (gamelist.json: " + why + "); the game will not be woven. Press [Install] again and allow the permission prompt."));
                }
            }

            // launch options the game needs (FNA: /gldevice:OpenGL), set in Steam as in the game's Properties
            string launch = Json.Str(g.Profile, "launch_options"), appId = g.SteamAppId ?? Json.Str(g.Profile, "steam_appid");
            if (launch != null && appId != null)
            {
                if (SteamLaunch.SteamRunning())
                    log.AppendLine(L.T("경고: Steam이 켜져 있어 실행 옵션 " + launch + "을 넣지 못했습니다. Steam을 완전히 끄고 다시 [설치]를 누르세요. 이 옵션이 없으면 3D가 되지 않습니다.",
                                       "Warning: Steam is running, so the launch option " + launch + " was not set. Exit Steam completely and press [Install] again. Without it there is no 3D."));
                else if (SteamLaunch.Apply(appId, launch, true).Count > 0)
                {
                    man["launch_options"] = new Dictionary<string, object> { { "appid", appId }, { "options", launch } };
                    log.AppendLine(L.T("Steam 실행 옵션: ", "Steam launch option: ") + launch);
                }
                else
                    log.AppendLine(L.T("경고: Steam 설정(localconfig.vdf)을 찾지 못했습니다. 게임 속성의 실행 옵션에 " + launch + "을 직접 넣으세요.",
                                       "Warning: Steam's settings (localconfig.vdf) were not found. Put " + launch + " into the game's launch options yourself."));
            }
            if (route != Route.OpenGL)
            {
                log.AppendLine(Defender.Notice());
                if (!Defender.Readable(Path.Combine(dir, "version.dll")))
                    log.AppendLine(L.T("경고: 백신이 version.dll을 막았습니다. [Defender 예외]를 누른 뒤 다시 설치하세요.",
                                       "Warning: an antivirus blocked version.dll. Press [Defender exclusion], then install again."));
            }

            man["version"] = 1;
            man["flato3d"] = AppInfo.Version;   // the release that installed it
            man["date"] = DateTime.Now.ToString("s");
            man["game"] = g.Title;
            man["exe"] = Path.GetFileName(exe);
            man["route"] = route;
            man["arch"] = arch;
            man["added"] = added;
            man["backups"] = backups;
            man["registry"] = regs;
            man["game_config"] = cfgs;
            File.WriteAllText(Path.Combine(dir, ManifestName), Json.Dump(man), new UTF8Encoding(false));
            log.AppendLine(L.T("설치 완료: ", "installed: ") + Route.Label(route) + ", " + arch);
            return log.ToString();
        }

        public static string Uninstall(string exeDir)
        {
            var log = new StringBuilder();
            var man = LoadManifest(exeDir);
            if (man == null) throw new Exception(L.T("설치 기록(Flato3D_install.json)이 없습니다.", "No install record (Flato3D_install.json)."));
            foreach (var a in Json.Arr(man, "added"))
            {
                string f = Path.Combine(exeDir, (string)a);
                if (File.Exists(f)) { File.Delete(f); log.AppendLine(L.T("삭제: ", "deleted: ") + a); }
            }
            foreach (string pat in new[] { "OGL3D.log", "OGL3D_frame*.bmp", "OGL3D_step*.bmp", "OGL3D_flicker*.bmp", "Flato3D_loader_*.log" })
                foreach (string f in Directory.GetFiles(exeDir, pat)) File.Delete(f);
            string bdir = Path.Combine(exeDir, BackupDir);
            foreach (var b in Json.Arr(man, "backups"))
            {
                string src = Path.Combine(bdir, (string)b), dst = Path.Combine(exeDir, (string)b);
                if (File.Exists(src) && !File.Exists(dst)) { File.Move(src, dst); log.AppendLine(L.T("되돌림: ", "restored: ") + b); }
            }
            if (Directory.Exists(bdir) && !Directory.EnumerateFileSystemEntries(bdir).Any()) Directory.Delete(bdir);
            foreach (var r in Json.Arr(man, "registry"))
            {
                var e = (Dictionary<string, object>)r;
                string key = Json.Str(e, "key"), name = Json.Str(e, "name"), old = Json.Str(e, "old");
                using (var k = Registry.CurrentUser.OpenSubKey(key.Substring(5), true))
                {
                    if (k == null) continue;
                    if (old == null) k.DeleteValue(name, false);
                    else if (Json.Str(e, "type") == "sz") k.SetValue(name, old, RegistryValueKind.String);
                    else k.SetValue(name, Convert.ToInt32(old, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
                }
                log.AppendLine(L.T("레지스트리 되돌림: ", "registry restored: ") + key + " " + name);
            }
            foreach (var c in Json.Arr(man, "game_config"))
            {
                var e = (Dictionary<string, object>)c;
                string f = Path.Combine(exeDir, Json.Str(e, "file")), old = Json.Str(e, "old");
                if (old == null || !File.Exists(f)) continue;   // a key the game did not have stays (the game ignores the default)
                File.WriteAllText(f, CfgSet(File.ReadAllText(f, Encoding.UTF8), Json.Str(e, "section"), Json.Str(e, "key"), old), new UTF8Encoding(false));
                log.AppendLine(L.T("게임 설정 되돌림: ", "game setting restored: ") + Json.Str(e, "file") + " [" + Json.Str(e, "section") + "] " + Json.Str(e, "key") + " = " + old);
            }
            var lo = Json.Obj(man, "launch_options");
            if (lo != null)
            {
                string launch = Json.Str(lo, "options");
                if (SteamLaunch.SteamRunning())
                    log.AppendLine(L.T("Steam이 켜져 있어 실행 옵션 " + launch + "을 빼지 못했습니다. 게임 속성에서 직접 지우세요.",
                                       "Steam is running, so the launch option " + launch + " stays. Remove it in the game's Properties."));
                else
                {
                    SteamLaunch.Apply(Json.Str(lo, "appid"), launch, false);
                    log.AppendLine(L.T("Steam 실행 옵션 뺌: ", "Steam launch option removed: ") + launch);
                }
            }
            if (Json.Str(man, "astradepth3d") != null && Astra.Installed)
            {
                string why, exe = Path.Combine(exeDir, Json.Str(man, "exe") ?? "");
                if (Astra.Unregister(exe, out why)) log.AppendLine(L.T("AstraDepth3D 목록에서 뺌: ", "removed from the AstraDepth3D list: ") + Json.Str(man, "astradepth3d"));
                else log.AppendLine(L.T("AstraDepth3D 목록에서 빼지 못함 (" + why + "): 그대로 두어도 해는 없습니다.", "Could not remove it from the AstraDepth3D list (" + why + "); leaving it there does no harm."));
            }
            File.Delete(Path.Combine(exeDir, ManifestName));
            log.AppendLine(L.T("제거 완료", "uninstalled"));
            return log.ToString();
        }

        // The user's latest status report for a game installed here (result, date, note), or null.
        public static Dictionary<string, object> UserStatus(string exeDir)
        {
            return exeDir == null ? null : Json.Obj(LoadManifest(exeDir), "user_status");
        }

        // The user's latest status report for the game, shown in the game list (only for games installed here).
        public static void RecordUserStatus(string dir, string result, string note)
        {
            var man = LoadManifest(dir);
            if (man == null) return;
            man["user_status"] = new Dictionary<string, object> {
                { "result", result }, { "date", DateTime.Now.ToString("MM-dd", CultureInfo.InvariantCulture) }, { "note", note ?? "" } };
            File.WriteAllText(Path.Combine(dir, ManifestName), Json.Dump(man), new UTF8Encoding(false));
        }

        // Defender exclusions added for the game (removed again on request when uninstalling)
        public static List<string> DefenderExclusions(string dir)
        {
            return Json.Arr(LoadManifest(dir), "defender").Select(x => (string)x).ToList();
        }

        public static void RecordDefender(string dir, string path, bool add)
        {
            var man = LoadManifest(dir);
            if (man == null) return;
            var list = DefenderExclusions(dir);
            list.RemoveAll(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase));
            if (add) list.Add(path);
            man["defender"] = list.Cast<object>().ToList();
            File.WriteAllText(Path.Combine(dir, ManifestName), Json.Dump(man), new UTF8Encoding(false));
        }

        internal static Dictionary<string, object> LoadManifest(string dir)
        {
            string f = Path.Combine(dir, ManifestName);
            return File.Exists(f) ? Json.Load(f) as Dictionary<string, object> : null;
        }

        // feet for adventure games (sprites stand where their bottom edge is), drawing order otherwise
        // Settings for the game's own files: the profile's "game_config", else for an AGS game (acsetup.cfg next
        // to the exe) the OpenGL driver, without which the wrapper never loads, and drawing at the screen
        // resolution, so the depth moves in screen pixels instead of the game's (Resonance: 320x240 steps of 18 px).
        static List<Dictionary<string, object>> GameConfig(Game g, string dir)
        {
            var list = Json.Arr(g.Profile, "game_config").OfType<Dictionary<string, object>>().ToList();
            if (list.Count > 0 || !File.Exists(Path.Combine(dir, "acsetup.cfg"))) return list;
            foreach (var kv in new[] { new[] { "driver", "OGL" }, new[] { "render_at_screenres", "1" } })
                list.Add(new Dictionary<string, object> { { "file", "acsetup.cfg" }, { "section", "graphics" }, { "key", kv[0] }, { "value", kv[1] } });
            return list;
        }

        // IniSet for a game's own file: an existing line keeps its spacing ("key=value" in acsetup.cfg).
        static string CfgSet(string text, string section, string key, string value)
        {
            var m = Regex.Match(text, @"(?ims)^\[" + Regex.Escape(section) + @"\][^\[]*?^(\s*" + Regex.Escape(key) + @"\s*=[ \t]*)[^\r\n]*");
            return m.Success ? text.Substring(0, m.Groups[1].Index + m.Groups[1].Length) + value + text.Substring(m.Index + m.Length)
                             : IniSet(text, section, key, value);
        }

        static string DefaultRule(Game g)
        {
            return Json.Str(g.Candidate, "depth_rule") == "feet_y" ? "feet" : "order";
        }

        static bool PixelOption(string section, string key)
        {
            return section == "Flat" && (key == "cache_ss" || key == "pixel_filter");
        }

        // Same priority in the UI and CLI: profile defaults, saved game settings, then explicit edits.
        internal static string ApplyPixels(string text, Options o, bool keep, Dictionary<string, object> flat, Dictionary<string, object> previousFlat)
        {
            var pixels = new PixelSettings(flat);
            if (!pixels.Enabled) return text;
            if (keep) pixels.ReadInstalled(text, previousFlat);
            if (pixels.CanScale)
                text = IniSet(text, "Flat", "cache_ss", (o.CacheSS ?? pixels.Scale).ToString(CultureInfo.InvariantCulture));
            return IniSet(text, "Flat", "pixel_filter", (o.PixelFilter ?? pixels.Filter).ToString(CultureInfo.InvariantCulture));
        }

        internal static string ApplyOptions(string text, Options o, bool keep)
        {
            if (!keep || o.SeparationChanged)
                text = IniSet(text, "Stereo", "separation", o.Separation.ToString("0.##", CultureInfo.InvariantCulture));
            text = IniSet(text, "Stereo", "output", o.Output);
            return IniSet(text, "Display", "upscale", o.Upscale ? "1" : "0");
        }

        // Value of key in [section], or null.
        public static string IniGet(string text, string section, string key)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            int start = lines.FindIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (start < 0) return null;
            var rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=\s*(.*?)\s*$", RegexOptions.IgnoreCase);
            for (int i = start + 1; i < lines.Count && !lines[i].TrimStart().StartsWith("["); ++i)
            {
                var m = rx.Match(lines[i]);
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }

        // Sets key = value in [section]; adds the key (or the section) when missing.
        public static string IniSet(string text, string section, string key, string value)
        {
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            int start = lines.FindIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (start < 0)
            {
                lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(key + " = " + value);
                return string.Join(nl, lines);
            }
            int end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith("["));
            if (end < 0) end = lines.Count;
            var rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=", RegexOptions.IgnoreCase);
            for (int i = start + 1; i < end; ++i)
                if (rx.IsMatch(lines[i])) { lines[i] = key + " = " + value; return string.Join(nl, lines); }
            lines.Insert(start + 1, key + " = " + value);
            return string.Join(nl, lines);
        }
    }

    // Steam launch options from a profile ("launch_options": FNA games choose OpenGL only with /gldevice:OpenGL,
    // read before any DLL of ours could step in). Written into every Steam account's localconfig.vdf, where
    // the game's Properties > Launch options keep them; options the user had stay. Steam rewrites that file
    // from memory when it exits, so it must be closed while the file is changed.
    static class SteamLaunch
    {
        public static bool SteamRunning() { return System.Diagnostics.Process.GetProcessesByName("steam").Length > 0; }

        public static List<string> Configs()
        {
            var list = new List<string>();
            string steam = Library.SteamPath(), ud = steam == null ? null : Path.Combine(steam, "userdata");
            if (ud == null || !Directory.Exists(ud)) return list;
            foreach (string d in Directory.GetDirectories(ud))
            {
                string f = Path.Combine(d, "config", "localconfig.vdf");
                if (File.Exists(f)) list.Add(f);
            }
            return list;
        }

        struct Tok { public int Start, End; public char Kind; public string Text; }   // Kind: 's' string, '{', '}'

        static List<Tok> Lex(string t)
        {
            var toks = new List<Tok>();
            for (int i = 0; i < t.Length; ++i)
            {
                char c = t[i];
                if (c == '{' || c == '}') toks.Add(new Tok { Start = i, End = i + 1, Kind = c });
                else if (c == '/' && i + 1 < t.Length && t[i + 1] == '/') { while (i < t.Length && t[i] != '\n') ++i; }
                else if (c == '"')
                {
                    var sb = new StringBuilder();
                    int j = i + 1;
                    for (; j < t.Length && t[j] != '"'; ++j)
                    {
                        if (t[j] == '\\' && j + 1 < t.Length) ++j;
                        sb.Append(t[j]);
                    }
                    toks.Add(new Tok { Start = i, End = j + 1, Kind = 's', Text = sb.ToString() });
                    i = j;
                }
            }
            return toks;
        }

        static string Quote(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        // options with ours added (add) or taken out again, as space-separated words
        static string Merge(string old, string ours, bool add)
        {
            var words = (old ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach (string w in ours.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                words.RemoveAll(x => string.Equals(x, w, StringComparison.OrdinalIgnoreCase));
                if (add) words.Add(w);
            }
            return string.Join(" ", words);
        }

        // Changes one localconfig.vdf: the game's LaunchOptions with ours added or removed. Returns the old value
        // ("" when there was none), or null when the file has no Software/Valve/Steam/apps block.
        static string Edit(string file, string appId, string ours, bool add)
        {
            string t = File.ReadAllText(file);
            string nl = t.Contains("\r\n") ? "\r\n" : "\n";
            var toks = Lex(t);
            var path = new List<string>();
            string[] apps = { "userlocalconfigstore", "software", "valve", "steam", "apps" };
            int appsClose = -1, appOpen = -1, appClose = -1, valueTok = -1;
            for (int k = 0; k < toks.Count; ++k)
            {
                Tok tk = toks[k];
                if (tk.Kind == '}')
                {
                    if (path.Count == 6 && appOpen >= 0 && appClose < 0) appClose = k;
                    if (path.Count == 5 && path.Select(p => p.ToLowerInvariant()).SequenceEqual(apps) && appsClose < 0) appsClose = k;
                    if (path.Count > 0) path.RemoveAt(path.Count - 1);
                    continue;
                }
                if (tk.Kind != 's' || k + 1 >= toks.Count) continue;
                if (toks[k + 1].Kind == '{')
                {
                    path.Add(tk.Text);
                    if (path.Count == 6 && tk.Text == appId && path.Take(5).Select(p => p.ToLowerInvariant()).SequenceEqual(apps)) appOpen = k + 1;
                    ++k;
                }
                else if (toks[k + 1].Kind == 's')
                {
                    if (appOpen >= 0 && appClose < 0 && path.Count == 6 && tk.Text.Equals("LaunchOptions", StringComparison.OrdinalIgnoreCase)) valueTok = k + 1;
                    ++k;
                }
            }
            if (appsClose < 0) return null;
            string old = valueTok >= 0 ? toks[valueTok].Text : "", now = Merge(old, ours, add);
            if (now == old) return old;
            string tabs6 = new string('\t', 6), tabs5 = new string('\t', 5);
            if (valueTok >= 0)
                t = t.Substring(0, toks[valueTok].Start) + Quote(now) + t.Substring(toks[valueTok].End);
            else if (appClose >= 0)   // the game's block, without launch options yet: before its closing brace
            {
                int at = t.LastIndexOf('\n', toks[appClose].Start) + 1;
                t = t.Substring(0, at) + tabs6 + "\"LaunchOptions\"\t\t" + Quote(now) + nl + t.Substring(at);
            }
            else   // no block for the game yet: one at the end of apps
            {
                int at = t.LastIndexOf('\n', toks[appsClose].Start) + 1;
                t = t.Substring(0, at) + tabs5 + Quote(appId) + nl + tabs5 + "{" + nl + tabs6 + "\"LaunchOptions\"\t\t" + Quote(now) + nl + tabs5 + "}" + nl + t.Substring(at);
            }
            if (!File.Exists(file + ".flato3d.bak")) File.Copy(file, file + ".flato3d.bak");   // as it was before Flato3D first changed it
            File.WriteAllText(file, t, new UTF8Encoding(false));
            return old;
        }

        // Adds (add) or removes the options in every account's localconfig.vdf; returns the files changed
        public static List<string> Apply(string appId, string ours, bool add)
        {
            var done = new List<string>();
            foreach (string f in Configs())
                if (Edit(f, appId, ours, add) != null) done.Add(f);
            return done;
        }
    }
}
