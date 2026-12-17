using HyperProsz;
using static HyperProsz.UiText;

internal static class PostUpdateAudit
{
    internal static void Run(UiLanguage language, string evidencePath)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        SetLanguage(language);
        AppAppearance.ConfigureNative(AppTheme.Dark);

        string folder = Path.GetDirectoryName(Path.GetFullPath(evidencePath))!;
        File.WriteAllText(Path.Combine(folder, "probe-pid.txt"), Environment.ProcessId.ToString());
        void Log(string text)
        {
            File.AppendAllText(evidencePath, $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}");
            Console.WriteLine(text);
        }

        string? copied = null;
        Exception? error = null;
        using var dialog = new UpdateCompletedDialog(AppTheme.Dark, ProductInfo.InstalledReleaseNotes(), text => copied = text);
        dialog.Shown += async (_, _) =>
        {
            try
            {
                Require(dialog.ActiveControl is TextBox { ReadOnly: true, Focused: true },
                    "The read-only notes must have initial focus.");
                var notes = (TextBox)dialog.ActiveControl!;
                Log("Fokus początkowy: " + notes.AccessibleName);
                await Task.Delay(750);
                var copy = TabTo(T("Skopiuj do schowka", "Copy to clipboard"));
                copy.PerformClick();
                Require(dialog.Visible && copied == notes.Text && copied?.Length > 0,
                    "Copy must pass the complete notes and leave the dialog open.");
                Log("Kopiowanie przekazało pełny opis i pozostawiło okno otwarte.");
                await Task.Delay(650);
                _ = TabTo(T("Otwórz hyperprosz", "Open hyperprosz"));
                await Task.Delay(650);
                var close = TabTo(T("Zamknij", "Close"));
                await Task.Delay(650);
                var key = Message.Create(close.Handle, 0x0100, (nint)Keys.Escape, 1);
                Require(close.PreProcessMessage(ref key), "Escape was not handled by the dialog.");
            }
            catch (Exception failure)
            {
                error = failure;
                dialog.Close();
            }

            Button TabTo(string name)
            {
                var current = dialog.ActiveControl ?? throw new InvalidOperationException("The dialog has no focused control.");
                var key = Message.Create(current.Handle, 0x0100, (nint)Keys.Tab, 1);
                Require(current.PreProcessMessage(ref key), "Tab was not handled by the dialog.");
                Require(dialog.ActiveControl is Button { Focused: true } && dialog.ActiveControl.AccessibleName == name,
                    $"Expected the focused button {name}, got {dialog.ActiveControl?.AccessibleName}.");
                Log("Tab: " + name);
                return (Button)dialog.ActiveControl!;
            }
        };
        var closed = dialog.ShowDialog();
        if (error is not null)
        {
            Log(error.ToString());
            throw error;
        }
        Require(closed == DialogResult.Cancel, "Escape did not close the notes.");
        Log("Escape zamknął opis.");

        CheckFinishedUpdate(open: false);
        CheckFinishedUpdate(open: true);
        CheckSettingsButtons();
        CheckQuadPanel();
        CheckFocusObserver();
        CheckTrayUpdate();

        void CheckTrayUpdate()
        {
            using var handler = new AwaitingUpdateResponse();
            using var client = new HttpClient(handler);
            var service = new UpdateService(Path.Combine(folder, UpdateService.AssetName), ProductInfo.Version, client);
            using var form = new MainForm(startHardware: false, settings: new AppSettings { AutomaticUpdates = false },
                settingsPath: Path.Combine(folder, "tray-check.ini"), updates: service);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var menu = (ContextMenuStrip)typeof(MainForm).GetField("trayMenu", flags)!.GetValue(form)!;
            var items = menu.Items.OfType<ToolStripMenuItem>().ToArray();
            string label = T("Sprawdź aktualizacje…", "Check for updates…");
            var check = items.Single(item => item.Text?.Replace("&", "", StringComparison.Ordinal) == label);
            Require(check.Enabled && menu.AccessibilityObject.Name == menu.AccessibleName,
                "The update command must be available in the named tray menu.");
            check.PerformClick();
            Require(handler.Requested?.AbsoluteUri == $"{UpdateService.Repository.Replace("github.com", "api.github.com/repos", StringComparison.Ordinal)}/releases/latest",
                "The tray command did not request the update feed.");
            Log("Pozycja menu zasobnika '" + label + "' uruchomiła sprawdzanie aktualizacji.");
        }

        void CheckSettingsButtons()
        {
            using var settings = new SettingsDialog(new AppSettings { Theme = AppTheme.Dark });
            Exception? failure = null;
            settings.Shown += async (_, _) =>
            {
                try
                {
                    var startup = Descendants(settings).OfType<CheckBox>().Single(
                        control => control.AccessibleName == T("Uruchamiaj z Windows", "Start with Windows"));
                    var shortcut = Descendants(settings).OfType<CheckBox>().Single(
                        control => control.AccessibleName?.StartsWith("Ctrl+Shift+F11", StringComparison.Ordinal) == true);
                    startup.Focus();
                    await Task.Delay(350);
                    var tab = Message.Create(startup.Handle, 0x0100, (nint)Keys.Tab, 1);
                    Require(startup.PreProcessMessage(ref tab) && shortcut.Focused && !shortcut.Checked,
                        "Tab should go from Windows startup to the unchecked shortcut.");
                    Log($"Fokus i stan: {shortcut.AccessibleName}, odznaczony.");
                    await Task.Delay(700);
                    shortcut.AccessibilityObject.DoDefaultAction();
                    Require(shortcut.Checked && settings.Selection.ToggleWindowShortcut,
                        "The accessible checkbox action must select the shortcut.");
                    Log("Akcja dostępności zaznaczyła skrót.");
                    var microphone = Descendants(settings).OfType<CheckBox>().Single(
                        control => control.AccessibleName?.StartsWith("Ctrl+Shift+F10", StringComparison.Ordinal) == true);
                    var editWindow = TabFrom(shortcut) as Button;
                    Require(editWindow is not null && editWindow.AccessibleName == T("Zmień skrót — pokazywanie okna",
                        "Change shortcut — showing the window"), "Tab must reach the window shortcut editor.");
                    Require(TabFrom(editWindow!) == microphone && !microphone.Checked,
                        "Tab must move to the separate hardware mute shortcut.");
                    Log($"Fokus i stan: {microphone.AccessibleName}, odznaczony.");
                    await Task.Delay(700);
                    microphone.AccessibilityObject.DoDefaultAction();
                    Require(settings.Selection.ToggleWindowShortcut && settings.Selection.ToggleMicrophoneShortcut,
                        "Both shortcuts can be enabled independently.");
                    var editMute = TabFrom(microphone) as Button;
                    var pattern = TabFrom(editMute!) as CheckBox;
                    Require(pattern is not null && !pattern.Checked &&
                        pattern.AccessibleName?.StartsWith("Ctrl+Shift+F8", StringComparison.Ordinal) == true,
                        "Tab must reach the optional pattern shortcut.");
                    Log($"Fokus i stan: {pattern!.AccessibleName}, odznaczony.");
                    await Task.Delay(750);
                    var editPattern = TabFrom(pattern) as Button;
                    Require(editPattern?.AccessibleName == T("Zmień skrót — zmianę charakterystyki QuadCast 2",
                        "Change shortcut — cycling the QuadCast 2 polar pattern"), "Tab must reach the named pattern editor.");
                    Log($"Fokus: {editPattern!.AccessibleName}.");
                    await Task.Delay(750);
                    using var editTimer = new System.Windows.Forms.Timer { Interval = 180 };
                    editTimer.Tick += async (_, _) =>
                    {
                        if (Application.OpenForms.OfType<ShortcutDialog>().SingleOrDefault() is not { Visible: true } editor)
                            return;
                        editTimer.Stop();
                        try
                        {
                            var editors = Descendants(editor).OfType<CheckBox>().ToArray();
                            Require(editors[0].Focused && editors[0].Checked && editors[1].Checked &&
                                TabFrom(editors[0]) == editors[1] && TabFrom(editors[1]) == editors[2] &&
                                TabFrom(editors[2]) == editors[3], "Modifiers must be reachable by Tab in a predictable order.");
                            var keyChoice = TabFrom(editors[3]) as ComboBox;
                            Require(keyChoice?.AccessibleName == T("Klawisz skrótu", "Shortcut key") &&
                                (string?)keyChoice.SelectedItem == "F8", "The key list must announce its label and current selection.");
                            Log($"Fokus i wartość: {keyChoice!.AccessibleName}, F8.");
                            await Task.Delay(750);
                            keyChoice.SelectedItem = "F9";
                            ((Button)editor.AcceptButton!).PerformClick();
                        }
                        catch (Exception exception) { failure = exception; editor.Close(); }
                    };
                    editTimer.Start();
                    editPattern.PerformClick();
                    if (failure is not null)
                        throw failure;
                    Require(settings.Selection.MicrophonePatternShortcutKeys.Key == Keys.F9 &&
                        !settings.Selection.CycleMicrophonePatternShortcut && editPattern.Focused,
                        "Editing the combination must preserve its optional state and return focus.");
                    Log("Zmieniono kombinację na Ctrl+Shift+F9 i zachowano fokus na przycisku.");
                    await Task.Delay(500);
                    var save = (Button)settings.AcceptButton!;
                    var cancel = (Button)settings.CancelButton!;
                    save.Focus();
                    Require(save.Focused && save.Left < cancel.Left, "Save should be the left button in Settings.");
                    await Task.Delay(500);
                    var key = Message.Create(save.Handle, 0x0100, (nint)Keys.Tab, 1);
                    Require(save.PreProcessMessage(ref key) && cancel.Focused, "Tab should go from Save to Cancel.");
                    Log($"Ustawienia, kolejność i fokus: {save.AccessibleName} → {cancel.AccessibleName}.");
                    await Task.Delay(500);
                    cancel.PerformClick();
                }
                catch (Exception exception) { failure = exception; settings.Close(); }
            };
            Require(settings.ShowDialog() == DialogResult.Cancel, "Cancel should close the Settings dialog.");
            if (failure is not null)
                throw failure;

            Control? TabFrom(Control control)
            {
                var key = Message.Create(control.Handle, 0x0100, (nint)Keys.Tab, 1);
                Require(control.PreProcessMessage(ref key), "Tab was not handled.");
                return Descendants(control.FindForm()!).SingleOrDefault(item => item.Focused);
            }
        }

        void CheckQuadPanel()
        {
            using var form = new MainForm(startHardware: false);
            form.DisplayQuadSettings(new(QuadPolarPattern.Stereo, true, 85, false) { Present = true });
            var tabs = Descendants(form).OfType<TabControl>().Single();
            var device = tabs.TabPages[0];
            var sound = tabs.TabPages[1];
            string[] names = [
                T("Wycisz sprzętowo mikrofon", "Hardware mute for microphone"),
                T("Wyłącz podświetlenie QuadCast 2", "Turn off QuadCast 2 lighting"),
                T("Filtr górnoprzepustowy mikrofonu", "Microphone high-pass filter"),
                T("Włącz odsłuch przez domyślne wyjście Windows", "Enable monitoring through the default Windows output")
            ];
            var controls = names.Select((name, index) => Descendants(index < 2 ? device : sound).OfType<CheckBox>()
                .Single(box => box.AccessibleName == name)).ToArray();
            Exception? failure = null;
            form.Shown += async (_, _) =>
            {
                try
                {
                    Require(tabs.TabPages.Count == 2 && device.Text == T("Ustawienia mikrofonu", "Microphone settings") &&
                        sound.Text == T("Ustawienia dźwięku mikrofonu", "Microphone sound settings"),
                        "A detected microphone exposes its two cards without headset cards.");
                    tabs.SelectedTab = device;
                    controls[^1].Enabled = true; // Expose the option for focus without starting live audio.
                    foreach (var box in controls)
                    {
                        tabs.SelectedTab = controls.Take(2).Contains(box) ? device : sound;
                        box.Focus();
                        Require(box.Focused && box.TabStop && box.AccessibilityObject.Role == AccessibleRole.CheckButton,
                            "The microphone control must have a native keyboard focus and checkbox role.");
                        Log("Panel mikrofonu: " + box.AccessibleName);
                        await Task.Delay(520);
                    }
                }
                catch (Exception exception) { failure = exception; }
                finally { form.Close(); }
            };
            form.ShowDialog();
            if (failure is not null)
                throw failure;
        }

        void CheckFocusObserver()
        {
            using var host = new Form { Text = "hyperprosz focus probe" };
            var other = new Button { Text = "Other control", AccessibleName = "Other control", Dock = DockStyle.Top };
            var target = new Button { Text = ProductInfo.Caption, AccessibleName = ProductInfo.Caption, Dock = DockStyle.Top };
            host.Controls.AddRange([other, target]);
            bool? focusedOnTarget = null;
            using var observer = new TrayFocusObserver(focused =>
            {
                if (host.IsHandleCreated)
                    host.BeginInvoke(() => focusedOnTarget = focused);
            }, processId => processId == Environment.ProcessId);
            Exception? failure = null;
            host.Shown += async (_, _) =>
            {
                try
                {
                    Require(await observer.Registered.WaitAsync(TimeSpan.FromSeconds(4)), "Could not register the UIA focus observer.");
                    _ = target.AccessibilityObject;
                    _ = other.AccessibilityObject;
                    other.Focus();
                    await Task.Delay(350);
                    target.Focus();
                    await WaitForFocus(true);
                    other.Focus();
                    await WaitForFocus(false);
                    Log("Natywny fokus UI Automation rozpoznał przycisk o nazwie aplikacji i wyjście z niego.");
                }
                catch (Exception exception) { failure = exception; }
                finally { host.Close(); }
            };
            host.ShowDialog();
            if (failure is not null)
                throw failure;

            async Task WaitForFocus(bool expected)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                while (focusedOnTarget != expected)
                    await Task.Delay(60, timeout.Token);
            }
        }

        void CheckFinishedUpdate(bool open)
        {
            using var form = new MainForm(startHardware: false);
            form.StartInTray();
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset);
            using var timer = new System.Windows.Forms.Timer { Interval = 120 };
            bool responded = false;
            Exception? failure = null;
            timer.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<UpdateCompletedDialog>().SingleOrDefault() is not { Visible: true } modal)
                    return;
                timer.Stop();
                try
                {
                    Require(ready.WaitOne(0) && !form.Visible, "Ready must be signaled while the main window stays hidden.");
                    var button = Descendants(modal).OfType<Button>().Single(control =>
                        control.DialogResult == (open ? DialogResult.OK : DialogResult.Cancel));
                    button.PerformClick();
                    responded = true;
                }
                catch (Exception exception)
                {
                    failure = exception;
                    modal.Close();
                }
            };
            timer.Start();
            form.CompleteUpdate(ready);
            if (failure is not null)
                throw failure;
            Require(responded && form.Visible == open, "Choosing Open or Close did not apply to the main window.");
            Log(open ? "Otwórz hyperprosz pokazał główne okno." : "Zamknij pozostawił główne okno ukryte.");
            form.Close();
        }
    }

    private sealed class AwaitingUpdateResponse : HttpMessageHandler
    {
        internal Uri? Requested { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested = request.RequestUri;
            return new TaskCompletionSource<HttpResponseMessage>().Task.WaitAsync(cancellationToken);
        }
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
