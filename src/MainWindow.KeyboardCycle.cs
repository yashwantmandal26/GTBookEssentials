using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GTBook {
    public sealed partial class MainWindow {
        private const string CycleFeedback = "keyboard-cycle";
        private static readonly string[] CycleIntervals = { "5 min", "10 min", "30 min", "1 hour" };
        private static readonly int[] CycleMinutes = { 5, 10, 30, 60 };
        private readonly Timer keyboardCycleTimer = new Timer();
        private bool keyboardCycleEnabled, keyboardStopping;
        private int keyboardCycleInterval;
        private RaisedButton keyboardCycleButton;
        private ComboBox keyboardCycleIntervalPicker;
        private Task keyboardCommandBatch = Task.FromResult(0);

        private void InitializeKeyboardCycle() {
            int saved = preview ? 5 : Store.KeyboardCycleMinutes();
            keyboardCycleInterval = Math.Max(0, Array.IndexOf(CycleMinutes, saved));
            keyboardCycleTimer.Tick += (s, e) => AdvanceKeyboardCycle();
            Disposed += (s, e) => keyboardCycleTimer.Dispose();
        }

        private void BuildKeyboardCycleControls(Panel actions) {
            keyboardCycleButton = (RaisedButton)Button("Cycle effects", ToggleKeyboardCycle);
            keyboardCycleButton.Font = new Font("Segoe UI", 9.5f);
            actions.Controls.Add(keyboardCycleButton);
            keyboardCycleIntervalPicker = Effect(actions, CycleIntervals, CycleIntervals[keyboardCycleInterval], 0);
            keyboardCycleIntervalPicker.DropDownWidth = S(110);
            keyboardCycleIntervalPicker.DropDownHeight = S(130);
            keyboardCycleIntervalPicker.AccessibleName = "Cycle interval";
            keyboardCycleIntervalPicker.AccessibleDescription = "Choose how long each Extra effect plays.";
            keyboardCycleIntervalPicker.SelectedIndexChanged += (s, e) => {
                int index = keyboardCycleIntervalPicker.SelectedIndex;
                if (index < 0 || index == keyboardCycleInterval) return;
                keyboardCycleInterval = index;
                ResetKeyboardCycleTimer();
                if (!preview) try { Store.SaveKeyboardCycleMinutes(CycleMinutes[index]); }
                catch (Exception error) { status.Text = "Cycle interval could not be saved: " + error.Message; Store.Log(status.Text); }
            };
            UpdateKeyboardCycleControls();
        }

        private void ToggleKeyboardCycle() {
            if (HardwareUnavailable || keyboardStopping) return;
            if (keyboardCycleEnabled) {
                SetKeyboardCycle(false);
                return;
            }
            if (!ExtraEffects.Contains(keyboard.Effect))
                keyboard.Effect = kbExtraEffect.SelectedItem as string ?? ExtraEffects.Names[0];
            SetKeyboardCycle(true);
            SyncKeyboardEditor();
            if (runningKeyboardEffect == null || runningKeyboardEffect.Effect != keyboard.Effect)
                QueueKeyboardInstant(CycleFeedback);
        }

        private void SetKeyboardCycle(bool enabled) {
            keyboardCycleEnabled = enabled;
            ResetKeyboardCycleTimer();
            UpdateKeyboardCycleControls();
        }

        private void KeyboardEffectSelected() {
            if (keyboardCycleEnabled) SetKeyboardCycle(ExtraEffects.Contains(keyboard.Effect));
        }

        private void ResetKeyboardCycleTimer() {
            keyboardCycleTimer.Stop();
            if (keyboardCycleEnabled && !HardwareUnavailable) {
                keyboardCycleTimer.Interval = CycleMinutes[keyboardCycleInterval] * 60 * 1000;
                keyboardCycleTimer.Start();
            }
        }

        private void AdvanceKeyboardCycle() {
            keyboardCycleTimer.Stop();
            if (!keyboardCycleEnabled || HardwareUnavailable) return;
            if (busy || keyboardPending > 0 || applyingProfile || previewDepth > 0 ||
                EffectMenuOpen(kbExtraEffect) || EffectMenuOpen(kbEffect) || EffectMenuOpen(keyboardCycleIntervalPicker)) {
                keyboardCycleTimer.Interval = 1000;
                keyboardCycleTimer.Start();
                return;
            }
            int index = Array.IndexOf(ExtraEffects.Names, keyboard.Effect);
            keyboard.Effect = ExtraEffects.Names[(index + 1) % ExtraEffects.Names.Length];
            SyncKeyboardEditor();
            ResetKeyboardCycleTimer();
            QueueKeyboardInstant(CycleFeedback);
        }

        private static bool EffectMenuOpen(ComboBox picker) {
            return picker != null && !picker.IsDisposed && picker.IsHandleCreated && picker.DroppedDown;
        }

        private void UpdateKeyboardCycleControls() {
            if (keyboardCycleButton != null && !keyboardCycleButton.IsDisposed) {
                keyboardCycleButton.Selected = keyboardCycleEnabled;
                keyboardCycleButton.AccessibleName = "Cycle effects: " + (keyboardCycleEnabled ? "on" : "off");
                keyboardCycleButton.Enabled = !keyboardStopping;
            }
            if (stopKeyboardButton != null && !stopKeyboardButton.IsDisposed)
                stopKeyboardButton.Enabled = !keyboardStopping && (keyboardTask != null || keyboardCycleEnabled);
        }

        private async Task StopKeyboardFromEditor() {
            if (keyboardStopping) return;
            keyboardStopping = true;
            SetKeyboardCycle(false);
            try {
                try { await keyboardCommandBatch; }
                catch (Exception error) { Store.Log(error.ToString()); }
                await operations.WaitAsync();
                try {
                    if (HardwareUnavailable) return;
                    bool stopped = keyboardTask != null;
                    await StopKeyboardAnimation();
                    if (!preview) try { Store.SaveFlag("resume-extra", false); }
                    catch (Exception error) { Store.Log(error.Message); }
                    if (stopped && !IsDisposed) {
                        if (stopKeyboardButton != null && !stopKeyboardButton.IsDisposed)
                            ((RaisedButton)stopKeyboardButton).Flash(lastKeyboardStopOk);
                        shortcutToast.Notify(new FeedbackNotice {
                            Kind = lastKeyboardStopOk ? FeedbackKind.Message : FeedbackKind.Error,
                            Title = lastKeyboardStopOk ? "Animation paused" : "Animation stopped with an error",
                            Detail = lastKeyboardStopOk ? "Last colour held. Your keyboard stays lit." : keyboardResult
                        });
                    }
                } finally { operations.Release(); }
            } catch (Exception error) {
                if (!IsDisposed) status.Text = error.Message;
                Store.Log(error.ToString());
            } finally {
                keyboardStopping = false;
                UpdateKeyboardCycleControls();
            }
        }
    }
}
