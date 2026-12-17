using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using SteadyLaser.Core;

namespace SteadyLaser.Probe;

/// <summary>Walks through phase 0's questions (docs/windows-plan.md), one panel at a time.</summary>
internal sealed class Steps : IDisposable
{
    private const string Skip = "ข้ามขั้นนี้", Done = "เสร็จแล้ว";
    private const int QuitHotKey = 1, ToggleHotKey = 2;

    private readonly Panel _panel;
    private readonly Settings _settings = new() { Mode = LaserMode.Always, HideCursor = false };
    private readonly LaserEngine _engine;
    private readonly NorwiiDongle _dongle;
    private readonly DongleSession _session;
    private readonly DongleCursor _cursor = new();
    private readonly HidDongle _hid = new();
    private readonly List<MonitorInfo> _monitors = MonitorInfo.All();
    private Overlay? _overlay;
    private RemoteKeys? _keys;

    public Steps(Panel panel)
    {
        _panel = panel;
        _settings.UseDongle = false;   // until its step
        _engine = new LaserEngine(_settings, () => Report.Now);
        _dongle = new NorwiiDongle(_hid.Send, () => Report.Now);
        _session = new DongleSession(_dongle, _engine, _settings, () => Report.Now, () => false);
        _session.Moved += MoveCursor;
    }

    public async Task Run()
    {
        Report.Log($"Steady Laser probe {Assembly.GetExecutingAssembly().GetName().Version}");
        if (!Native.RegisterHotKey(_panel.Handle, QuitHotKey, 0x4003, 'Q')) Report.Log("hotkey Ctrl+Alt+Q is taken");
        Report.Log($"hotkey Ctrl+Alt+L: {(Native.RegisterHotKey(_panel.Handle, ToggleHotKey, 0x4003, 'L') ? "free" : "taken")}");
        _panel.HotKey += id =>
        {
            if (id != QuitHotKey) return;
            Report.Log("quit with Ctrl+Alt+Q");
            Application.Current.Shutdown();
        };

        (string Name, Func<Task> Step)[] steps =
        [
            ("machine", Machine), ("overlay", ShowOverlay), ("mouse", TakeMouse), ("cursor", HideCursor),
            ("smoothness", Smoothness), ("dongle", UseDongle), ("keys", UseKeys),
        ];
        for (var i = 0; i < steps.Length; i++)
        {
            var (name, step) = steps[i];
            _panel.Progress = $"ขั้นที่ {i + 1} จาก {steps.Length}";
            Report.Section(name);
            try
            {
                await step();
            }
            catch (Exception e)
            {
                Report.Error(name, e);
                _panel.Show("ขั้นนี้ทำไม่สำเร็จ", $"{e.Message}\n\nบันทึกไว้ในผลแล้ว ไปขั้นต่อไปได้เลย");
                await _panel.Ask("ต่อไป");
            }
        }
        await Finish();
    }

    private async Task<string> Question(string title, string text, params string[] choices)
    {
        _panel.Show(title, text);
        var answer = await _panel.Ask(choices);
        Report.Answer(text.ReplaceLineEndings(" "), answer);
        return answer;
    }

    private static Task Wait(double seconds) => Task.Delay(TimeSpan.FromSeconds(seconds));

    // 1. The machine

    private async Task Machine()
    {
        Report.Log($"{RuntimeInformation.OSDescription}, {RuntimeInformation.OSArchitecture}, process {RuntimeInformation.ProcessArchitecture}, .NET {Environment.Version}");
        foreach (var m in _monitors)
            Report.Log($"monitor {m.Bounds.Width}x{m.Bounds.Height} at {m.Bounds.X},{m.Bounds.Y}, scale {m.Scale:P0}, {m.Hertz} Hz, work area {m.WorkArea.Width}x{m.WorkArea.Height} at {m.WorkArea.X},{m.WorkArea.Y}{(m.Primary ? ", primary" : "")}");
        foreach (var c in HidCollection.Find(DongleProtocol.VendorId)) Report.Log($"hid {c}");

        var presenter = Process.GetProcesses().Where(p => p.ProcessName.Contains("norwii", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var p in presenter) Report.Log($"running: {p.ProcessName}");

        _panel.Show("ทดสอบก่อนทำแอป Windows",
            "ใช้เวลาราว 5–10 นาที เตรียมไว้ก่อน:\n" +
            "• เสียบ dongle ของ Norwii และเปิดรีโมต\n" +
            "• เปิดไฟล์ PowerPoint ที่มีหลายสไลด์\n" +
            (presenter.Count > 0 ? "• ⚠ ปิดแอป Norwii Presenter ก่อน (เปิดอยู่ตอนนี้)\n" : "") +
            "\nแผงนี้ลากย้ายได้ ปุ่มฉุกเฉินคือ Ctrl+Alt+Q: ปิดโปรแกรมและคืนเคอร์เซอร์");
        await _panel.Ask("เริ่ม");
    }

    // 2. Above a full-screen slideshow, and out of the mouse's way

    private async Task ShowOverlay()
    {
        foreach (var recipe in Enum.GetValues<OverlayRecipe>())
        {
            try
            {
                _overlay = new Overlay(recipe, _monitors, _engine, _settings);
            }
            catch (Exception e)
            {
                Report.Error($"overlay {recipe}", e);
                continue;
            }
            _panel.Raise();
            Report.Log($"overlay {recipe} on {_overlay.Adapters}");
            await Wait(0.5);
            if (await Question("เลเซอร์บนจอ", "ขยับเมาส์ดู เห็นจุดเลเซอร์สีแดงมีหางตามเคอร์เซอร์ไหม", "เห็น", "ไม่เห็น") == "เห็น") break;
            _overlay.Dispose();
            _overlay = null;
        }
        if (_overlay is null) throw new InvalidOperationException("ไม่มีวิธีไหนวาดเลเซอร์ขึ้นจอได้");

        _panel.Show("เหนือสไลด์โชว์", "เปิดสไลด์โชว์ใน PowerPoint (กด F5) แล้วขยับเมาส์บนสไลด์");
        await _panel.Ask("เปิดสไลด์โชว์แล้ว");
        LogForeground();
        if (await Question("เหนือสไลด์โชว์", "เห็นเลเซอร์อยู่เหนือสไลด์ไหม", "เห็น", "ไม่เห็น") == "ไม่เห็น")
        {
            _overlay.Raise();
            _panel.Raise();
            await Question("เหนือสไลด์โชว์", "สั่งยกขึ้นบนสุดใหม่แล้ว ตอนนี้เห็นไหม", "เห็น", "ยังไม่เห็น");
        }
        await Question("คลิกทะลุ", "คลิกซ้ายบนสไลด์หนึ่งครั้ง (ไม่ใช่บนแผงนี้) สไลด์เลื่อนไปหน้าถัดไปไหม", "เลื่อน", "ไม่เลื่อน");
        LogForeground();
    }

    private static void LogForeground()
    {
        var hwnd = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(hwnd, out var id);
        Native.GetWindowRect(hwnd, out var r);
        // Not its title: that has the file's name in it.
        string process;
        try { process = Process.GetProcessById((int)id).ProcessName; }
        catch (ArgumentException) { process = "?"; }
        Report.Log($"in front: {process}, class {Native.ClassName(hwnd)}, {r.Right - r.Left}x{r.Bottom - r.Top}");
    }

    // 3. Taking the mouse, as while the laser button is held

    private async Task TakeMouse()
    {
        if (_overlay is not { } overlay) return;
        foreach (var withAbsorber in new[] { false, true })
        {
            _panel.Show("เมาส์ไม่โดนสไลด์", "กด \"เริ่ม\" แล้วคลิกบนสไลด์รัวๆ 8 วินาที ระหว่างนั้นสไลด์ต้องไม่เลื่อน และลูกศรเมาส์ควรหายไป เหลือแต่เลเซอร์");
            if (await _panel.Ask("เริ่ม", Skip) == Skip) return;

            var before = Native.GetForegroundWindow();
            int clicks = overlay.Clicks, moves = overlay.MouseMoves;
            overlay.HidesOwnCursor = true;
            overlay.Absorb(true, withAbsorber);
            _panel.Raise();
            await Wait(0.3);
            var monitor = _monitors.First(m => m.Primary);
            var center = new Native.POINT((int)(monitor.Bounds.X + monitor.Bounds.Width / 2), (int)(monitor.Bounds.Y + monitor.Bounds.Height / 2));
            var takes = overlay.Owns(Native.WindowFromPoint(center));
            Native.GetWindowRect(Native.FindWindowW("Shell_TrayWnd", null), out var bar);
            var overBar = overlay.Owns(Native.WindowFromPoint(new((bar.Left + bar.Right) / 2, (bar.Top + bar.Bottom) / 2)));
            for (var left = 8; left > 0; left--)
            {
                _panel.Live($"คลิกบนสไลด์… อีก {left} วินาที");
                await Wait(1);
            }
            overlay.Absorb(false);
            overlay.HidesOwnCursor = false;
            await Wait(0.2);
            Report.Log($"{(withAbsorber ? "faint window" : "overlay itself")}: takes the mouse {takes}, over the taskbar {overBar}, " +
                $"{overlay.Clicks - clicks} clicks, {overlay.MouseMoves - moves} moves, " +
                $"focus {(Native.GetForegroundWindow() == before ? "kept" : "LOST")}, lets go after {!overlay.Owns(Native.WindowFromPoint(center))}");
            LogForeground();
            var stayed = await Question("เมาส์ไม่โดนสไลด์", "ตอนคลิก 8 วินาทีนั้น สไลด์อยู่นิ่งไหม", "นิ่ง", "เลื่อน");
            var gone = await Question("เมาส์ไม่โดนสไลด์", "ลูกศรเมาส์หายไปไหม (เห็นแต่เลเซอร์)", "หาย", "ยังเห็น");
            if (takes && stayed == "นิ่ง" && gone == "หาย") return;   // no need for the fallback
        }
    }

    // 4. Hiding the cursor over other apps, and getting it back

    private async Task HideCursor()
    {
        foreach (var method in new[] { CursorHiding.Magnifier, CursorHiding.SystemCursors })
        {
            _panel.Show("ซ่อนลูกศรเมาส์", "กด \"เริ่ม\" แล้วขยับเมาส์บนสไลด์ 6 วินาที ดูว่าลูกศรหายไปเหลือแต่เลเซอร์ไหม แล้วจะคืนให้เอง");
            if (await _panel.Ask("เริ่ม", Skip) == Skip) return;

            Report.Log($"{method}: before, {CursorHiding.State()}");
            Report.Log($"{method}: hide -> {CursorHiding.Hide(method)}");
            for (var left = 6; left > 0; left--)
            {
                _panel.Live($"ขยับเมาส์บนสไลด์… อีก {left} วินาที");
                await Wait(1);
            }
            Report.Log($"{method}: hidden, {CursorHiding.State()}");
            Report.Log($"restore -> {CursorHiding.Restore()}");
            await Wait(0.5);
            Report.Log($"{method}: after, {CursorHiding.State()}");
            var hid = await Question("ซ่อนลูกศรเมาส์", "ระหว่างนั้นลูกศรหายไปไหม", "หายตลอด", "หายบ้างโผล่บ้าง", "ไม่หาย");
            if (await Question("ซ่อนลูกศรเมาส์", "ตอนนี้ลูกศรกลับมาเหมือนเดิมไหม", "กลับมาแล้ว", "ไม่กลับ") == "ไม่กลับ")
                await Question("ซ่อนลูกศรเมาส์", "ลองล็อกเครื่อง (Win+L) แล้วปลดล็อก ลูกศรกลับมาไหม", "กลับมาแล้ว", "ยังไม่กลับ");
            if (hid == "ไม่หาย") continue;

            _panel.Show("ถ้าแอปหลุดกลางทาง",
                "คราวนี้จะให้โปรแกรมย่อยซ่อนลูกศร แล้วบังคับปิดมัน ดูว่าลูกศรกลับมาช่วงไหน ใช้เวลา 10 วินาที ถึงลูกศรหาย เลเซอร์ยังชี้ตำแหน่งให้ และจะคืนให้เองตอนจบ");
            if (await _panel.Ask("เริ่ม", Skip) == Skip) continue;
            var (child, result) = await CursorHiding.StartChild(method);
            using (child)
            {
                Report.Log($"{method}: in another process -> {result}");
                _panel.Live("ช่วง 1: ซ่อนอยู่ (ขยับเมาส์ดู)");
                await Wait(3);
                Report.Log($"{method}: hidden by it, {CursorHiding.State()}");
                child.Kill();
                await child.WaitForExitAsync();
            }
            _panel.Live("ช่วง 2: โปรแกรมย่อยถูกบังคับปิดแล้ว (ขยับเมาส์ดู)");
            await Wait(5);
            Report.Log($"{method}: it was killed 5 s ago, {CursorHiding.State()}");
            Report.Log($"restore -> {CursorHiding.Restore()}");
            _panel.Live("ช่วง 3: สั่งคืนลูกศรแล้ว (ขยับเมาส์ดู)");
            await Wait(2);
            Report.Log($"{method}: restored, {CursorHiding.State()}");
            await Question("ถ้าแอปหลุดกลางทาง", "ลูกศรกลับมาตอนไหน", "ช่วง 2 (กลับเอง)", "ช่วง 3 (ต้องสั่งคืน)", "ยังไม่กลับ", "ไม่ได้หายเลย");
        }
    }

    // 5. Is the drawing smooth?

    private async Task Smoothness()
    {
        if (_overlay is not { } overlay) return;
        _panel.Show("ความลื่น", "เลเซอร์จะวิ่งเอง 5 วินาที แล้วสลับเป็นสปอตไลต์อีก 5 วินาที ดูว่าลื่นไหม");
        if (await _panel.Ask("เริ่ม", Skip) == Skip) return;

        Native.GetCursorPos(out var c);
        var monitor = _monitors.FirstOrDefault(m => m.Bounds.Contains(new Point2(c.X, c.Y))) ?? _monitors[0];
        var b = monitor.Bounds;
        overlay.Follow(t => new Point2(
            b.X + b.Width * (0.5 + 0.33 * Math.Sin(t * 2.3)), b.Y + b.Height * (0.5 + 0.33 * Math.Sin(t * 3.1))));
        foreach (var kind in new[] { PointerKind.Laser, PointerKind.Spotlight })
        {
            lock (overlay.Gate) _settings.Kind = kind;
            await Wait(0.5);
            var cpu = await Cpu(5, () => overlay.StartTiming());
            var f = overlay.StopTiming(monitor.Hertz);
            Report.Log($"{kind} at {monitor.Hertz} Hz on {b.Width}x{b.Height}: {f.Frames} frames, average {f.AverageMs:0.00} ms, " +
                $"median {f.MedianMs:0.00}, 99% under {f.P99Ms:0.00}, worst {f.MaxMs:0.00}, {f.Late} late, {cpu:0.0}% of one core");
        }
        lock (overlay.Gate) _settings.Kind = PointerKind.Laser;
        overlay.Follow(null);
        _panel.Live("วัดตอนอยู่นิ่ง 4 วินาที อย่าเพิ่งขยับเมาส์");
        await Wait(1);
        Report.Log($"idle: {await Cpu(3):0.0}% of one core");
        await Question("ความลื่น", "เลเซอร์กับสปอตไลต์ที่วิ่งเมื่อกี้ ลื่นไหม", "ลื่น", "กระตุกนิดหน่อย", "กระตุกมาก");
    }

    private static async Task<double> Cpu(double seconds, Action? start = null)
    {
        using var me = Process.GetCurrentProcess();
        var (cpu, at) = (me.TotalProcessorTime, Report.Now);
        start?.Invoke();
        await Wait(seconds);
        me.Refresh();
        return (me.TotalProcessorTime - cpu).TotalSeconds / (Report.Now - at) * 100;
    }

    // 6. The remote through its dongle

    private async Task UseDongle()
    {
        var all = HidCollection.Find(DongleProtocol.VendorId);
        while (!all.Any(c => c.IsVendorPage))
        {
            foreach (var c in all) Report.Log($"hid {c}");
            _panel.Show("Dongle", "ยังไม่เจอ dongle ของ Norwii เสียบแล้วกด \"ลองใหม่\"");
            if (await _panel.Ask("ลองใหม่", Skip) == Skip)
            {
                Report.Log("no dongle");
                return;
            }
            all = HidCollection.Find(DongleProtocol.VendorId);
        }
        _hid.Open(all.Where(c => c.IsVendorPage));
        if (!_hid.IsOpen) throw new IOException("เปิด dongle ไม่ได้ อาจมีแอปอื่นใช้อยู่");

        bool took = false, down = false, up = false, twice = false, finished = false;
        int motions = 0, moved = 0;
        double first = 0, last = 0;
        string Status() => string.Join("\n",
            Check(took, "รีโมตตอบรับแล้ว (ถ้ายังไม่ขึ้น กดปุ่มอะไรก็ได้ปลุกรีโมต)"),
            Check(down, "กดค้าง Pointer"),
            Check(moved > 50, $"หมุนรีโมตระหว่างกดค้าง ({motions} ครั้ง{(last > first ? $", {(motions - 1) / (last - first):0}/วินาที" : "")})"),
            Check(up, "ปล่อยปุ่ม"),
            Check(twice, "ดับเบิลคลิก Pointer"));

        void Seen(DongleEvent e)
        {
            if (e is DongleEvent.Motion(var dx, var dy))
            {
                if (motions++ == 0) first = Report.Now;
                last = Report.Now;
                moved += Math.Abs(dx) + Math.Abs(dy);
            }
            else
            {
                Report.Log($"dongle: {e}");
                if (finished) return;
                took |= e is DongleEvent.AppFlag(var flag) && flag == DongleProtocol.AppFlag(DongleMode.Pointer);
                down |= e is DongleEvent.PointerDown;
                up |= down && e is DongleEvent.PointerUp;
                if (e is DongleEvent.PointerDoubleClick)
                {
                    twice = true;
                    _settings.SetPointer(PointerChoice.Laser);   // it went round to the spotlight
                }
            }
            if (finished) return;
            _panel.Live(Status());
            if (took && down && up && twice && moved > 50) _panel.Choose(Done);
        }

        _hid.Received += report => _panel.Dispatcher.BeginInvoke(() => { lock (Sync) _dongle.Received(report); });
        _dongle.Event += Seen;
        var silence = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
        silence.Tick += (_, _) => { lock (Sync) _session.CheckSilence(); };
        silence.Start();
        using var keys = _keys = new RemoteKeys(_panel.Handle);
        keys.Seen += s => Report.Log($"raw input meanwhile: {s}");
        _panel.RawInput += keys.Input;
        try
        {
            _panel.Show("Dongle", "เลเซอร์ต้องขยับตามรีโมต ทำตามนี้:\n1. กดค้าง Pointer แล้วหมุนรีโมตไปมา 3 วินาที\n2. ปล่อย\n3. ดับเบิลคลิก Pointer");
            lock (Sync)
            {
                _settings.Mode = LaserMode.Hold;
                _settings.UseDongle = true;
                _dongle.Attached(_hid.Name);
            }
            await Wait(0.05);
            lock (Sync) _dongle.Remind(now: true);
            _panel.Live(Status());
            var how = await _panel.Ask(Done, Skip);
            finished = true;
            Report.Log($"{how}: answered {took}, down {down}, up {up}, double click {twice}, {motions} motion reports, " +
                $"{(last > first ? (motions - 1) / (last - first) : 0):0}/s, remote moved the mouse itself {keys.Moves} times");
            if (down) await Question("Dongle", "ตอนกดค้าง เลเซอร์ขึ้น ขยับตามรีโมต และหายตอนปล่อยใช่ไหม", "ใช่", "ขึ้นแต่ไม่ขยับ", "ไม่ขึ้น", "แบบอื่น");

            // Its own laser
            lock (Sync) _settings.SetPointer(PointerChoice.Physical);
            _panel.Show("เลเซอร์จริงของรีโมต", "กดค้าง Pointer อีกครั้ง คราวนี้รีโมตควรยิงเลเซอร์จริงของมันเอง (อย่าส่องตา)");
            var physical = await _panel.Ask("ยิง", "ไม่ยิง", Skip);
            Report.Answer("physical laser fires", physical);
            lock (Sync) _settings.SetPointer(PointerChoice.Laser);
            await Wait(0.3);
        }
        finally
        {
            silence.Stop();
            _panel.RawInput -= keys.Input;
            _keys = null;
            lock (Sync)
            {
                _settings.UseDongle = false;   // tells the dongle the app is gone
                _settings.Mode = LaserMode.Always;
            }
            await Wait(0.5);
            Report.Log($"told it the app is gone, answered {_dongle.RemoteAnswered}");
        }
    }

    private readonly Lock _noOverlay = new();
    private Lock Sync => _overlay?.Gate ?? _noOverlay;

    private static string Check(bool done, string text) => (done ? "✓ " : "○ ") + text;

    private void MoveCursor(int dx, int dy)
    {
        Native.GetCursorPos(out var p);
        var to = _cursor.Moved(new Point2(p.X, p.Y), dx, dy, [.. _monitors.Select(m => m.ToScreen())]);
        Native.SetCursorPos((int)to.X, (int)to.Y);
    }

    // 7. The remote without the dongle's help

    private async Task UseKeys()
    {
        var intro = "รีโมตจะทำงานแบบไม่มีแอปคุยด้วย เปิดสไลด์โชว์ไว้ แล้วกดค้าง Pointer 2 วินาทีแล้วปล่อย ทำ 2 รอบ\n\n" +
            "⚠ ถ้าจอล็อก แปลว่ารีโมตอยู่ในโหมด Mac (ส่ง Win+L แทน Ctrl+L) ให้ปลดล็อกแล้วตอบว่า \"จอล็อก\" ในคำถามถัดไป";
        await Watch("ปุ่มจากรีโมตโดยตรง", intro, "through the dongle");
        await Question("PowerPoint", "ตอนกดค้าง Pointer เห็นจุดเลเซอร์ของ PowerPoint เองโผล่มาด้วยไหม (นอกจากจุดมีหางของโปรแกรมนี้)",
            "เห็น", "ไม่เห็น", "จอล็อก", "ปุ่มไม่ทำอะไร");
        await Watch("ต่อ Bluetooth ตรง", "ถ้ารีโมตต่อ Bluetooth กับเครื่องนี้ได้ ให้ถอด dongle ต่อ Bluetooth แล้วกดค้าง Pointer 2 รอบ ถ้าไม่สะดวก กดข้ามได้", "over Bluetooth");
    }

    private async Task Watch(string title, string text, string how)
    {
        var pointer = new PointerShortcut();
        int starts = 0, ends = 0;
        var recent = new Queue<string>();
        using var keys = _keys = new RemoteKeys(_panel.Handle);
        keys.Key += (scan, extended, down) =>
        {
            if (pointer.Key(scan, extended, down) is not { } press) return;
            if (press == PointerShortcut.Press.Down) starts++; else ends++;
        };
        keys.Seen += s =>
        {
            Report.Log(s);
            recent.Enqueue(s);
            if (recent.Count > 6) recent.Dequeue();
            _panel.Live($"เริ่มกด {starts} ครั้ง, ปล่อย {ends} ครั้ง\n{string.Join("\n", recent)}");
        };
        _panel.RawInput += keys.Input;
        _panel.Show(title, text);
        _panel.Live("รอปุ่มจากรีโมต…");
        var answer = await _panel.Ask(Done, Skip);
        _panel.RawInput -= keys.Input;
        _keys = null;
        Report.Log($"{how}: {answer}, {starts} starts, {ends} ends, {keys.Moves} mouse moves");
        foreach (var c in HidCollection.Find(DongleProtocol.VendorId)) Report.Log($"hid {c}");
    }

    private async Task Finish()
    {
        Report.Section("end");
        _panel.Progress = "เสร็จแล้ว";
        CleanUp();
        _panel.Show("ทดสอบครบแล้ว", $"ผลอยู่ในไฟล์นี้ ส่งให้ Claude ได้เลย หรือกดคัดลอกแล้ววางในแชต\n{Report.FilePath}");
        while (true)
        {
            switch (await _panel.Ask("คัดลอกผล", "เปิดไฟล์", "ปิด"))
            {
                case "คัดลอกผล":
                    try
                    {
                        Clipboard.SetText(Report.Text);
                        _panel.Live("คัดลอกแล้ว");
                    }
                    catch (COMException) { _panel.Live("คัดลอกไม่ได้ ใช้ไฟล์แทน"); }
                    break;
                case "เปิดไฟล์":
                    try { Process.Start(new ProcessStartInfo(Report.FilePath) { UseShellExecute = true }); }
                    catch (Win32Exception e) { _panel.Live(e.Message); }
                    break;
                default:
                    return;
            }
        }
    }

    private bool _clean;

    private void CleanUp()
    {
        if (_clean) return;
        _clean = true;
        if (_hid.IsOpen) _dongle.Stop();
        _hid.Dispose();
        _keys?.Dispose();
        _overlay?.Dispose();
        _overlay = null;
        Native.UnregisterHotKey(_panel.Handle, QuitHotKey);
        Native.UnregisterHotKey(_panel.Handle, ToggleHotKey);
        Report.Log($"restore -> {CursorHiding.Restore()}");
    }

    public void Dispose() => CleanUp();
}
