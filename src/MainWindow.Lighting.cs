using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GTBook {
    public sealed partial class MainWindow {
        Button profilesButton;
        CheckBox dimOnBattery;
        bool batteryLightingEnabled, dimLighting, applyingProfile;
        readonly Timer lightingPowerTimer = new Timer { Interval = 350 };
        int keyboardApplied, rearApplied;

        void InitializeLightingPower() {
            batteryLightingEnabled = !preview && Store.Flag("dim-lighting-on-battery");
            dimLighting = ShouldDimLighting();
            lightingPowerTimer.Tick += async delegate {
                if (busy || rearBusy || applyingProfile || keyboardPending > 0 || rearEditTimer.Enabled) return;
                lightingPowerTimer.Stop();
                if (HardwareUnavailable || preview) return;
                try { await ReapplyLightingPower(); }
                catch (Exception error) { status.Text = error.Message; Store.Log(error.ToString()); }
            };
            Disposed += delegate { lightingPowerTimer.Dispose(); };
        }

        bool ShouldDimLighting() {
            return batteryLightingEnabled && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
        }

        void UpdateLightingPower() {
            bool dim = ShouldDimLighting();
            if (dim == dimLighting) return;
            dimLighting = dim;
            if (!preview) lightingPowerTimer.Start();
        }

        async Task RestoreNativeBrightness() {
            var saved = Store.Load("keyboard");
            if (saved.Action != "keyboard" || ExtraEffects.Contains(saved.Effect) || saved.Brightness == 0) return;
            saved.Feedback = "keyboard-brightness";
            await Run(saved, null, true);
        }

        async Task ReapplyLightingPower() {
            int generation = hardwareGeneration, revision = rearCommandRevision;
            var active = runningKeyboardEffect;
            if (active != null && active.Brightness > 0) {
                await StartKeyboardAnimation(active, true, true);
            } else if (keyboardTask == null) {
                await RestoreNativeBrightness();
            }
            if (!CanRestoreRear(generation, revision) || rearState.PowerOn != true) return;
            var look = rearState.AppliedLook();
            if (look == null || look.Effect == "Default" || look.Brightness == 0) return;
            if (rearState.MusicActive) await StartMusicCore(Copy(look, "rear-music"), true);
            else if (!RearLighting.IsMusic(look.Effect)) await Run(Copy(look, "rear"), null, true);
        }

        void AddLightingTools() {
            profilesButton = Button("RGB profiles", async delegate {
                try {
                    var profile = ChooseLightingProfile();
                    if (profile != null) await ApplyLightingProfile(profile);
                } catch (Exception error) {
                    status.Text = "Lighting profile: " + error.Message;
                    Store.Log(error.ToString());
                }
            });
            dimOnBattery = new CheckBox {
                Text = "Dim 50% on battery", Checked = batteryLightingEnabled,
                ForeColor = ink, BackColor = Color.Transparent, AutoSize = false
            };
            dimOnBattery.CheckedChanged += delegate {
                if (dimOnBattery.Checked == batteryLightingEnabled) return;
                try {
                    if (!preview) Store.SaveFlag("dim-lighting-on-battery", dimOnBattery.Checked);
                    batteryLightingEnabled = dimOnBattery.Checked;
                    UpdateLightingPower();
                } catch (Exception error) {
                    dimOnBattery.Checked = batteryLightingEnabled;
                    status.Text = error.Message;
                }
            };
            lightingTabs.Controls.AddRange(new Control[] { profilesButton, dimOnBattery });
        }

        void LayoutLightingTools(int available, bool wide) {
            int gap = S(8), buttonWidth = S(122), checkWidth = S(192);
            bool wrap = !wide && available < S(578);
            lightingTabs.Size = new Size(available, S(wrap ? 72 : 36));
            lightingTabs.Margin = new Padding(0, 0, 0, S(6));
            keyboardTabBtn.Visible = rearTabBtn.Visible = !wide;
            keyboardTabBtn.Selected = !lightingShowRear;
            rearTabBtn.Selected = lightingShowRear;
            int tabsWidth = wrap ? available : available - buttonWidth - checkWidth - gap * 2;
            int width = Math.Min(S(205), (tabsWidth - gap) / 2);
            keyboardTabBtn.Text = width < S(146) ? "Keyboard" : "Keyboard zone";
            rearTabBtn.Text = width < S(146) ? "Rear bar" : "Rear light bar";
            keyboardTabBtn.SetBounds(0, 0, width, S(34));
            rearTabBtn.SetBounds(width + gap, 0, width, S(34));
            int left = wide || wrap ? 0 : 2 * (width + gap);
            int top = wrap ? S(38) : 0;
            profilesButton.SetBounds(left, top, buttonWidth, S(34));
            dimOnBattery.SetBounds(left + buttonWidth + gap, top, available - left - buttonWidth - gap, S(34));
            page.SetFlowBreak(lightingTabs, wide);
        }

        LightingProfile ChooseLightingProfile() {
            var profiles = LightingProfiles.Load();
            using (var dialog = new Form {
                Text = "RGB profiles", FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, BackColor = Theme.White, ForeColor = ink, Font = Font,
                ClientSize = new Size(S(450), S(350))
            }) {
                dialog.HandleCreated += delegate { Theme.ApplyChrome(dialog); };
                var title = Label("Saved lighting profiles", 13f, true);
                title.SetBounds(S(20), S(14), S(410), S(30));
                var list = new ListBox { IntegralHeight = false, AccessibleName = "Saved RGB profiles",
                    BackColor = Theme.White, ForeColor = ink, HorizontalScrollbar = true };
                list.SetBounds(S(20), S(50), S(410), S(112));
                var nameLabel = Label("Save current keyboard and rear lighting as", 9f);
                nameLabel.SetBounds(S(20), S(176), S(410), S(24));
                var name = new TextBox { MaxLength = 40, AccessibleName = "Profile name", BackColor = Theme.White, ForeColor = ink };
                name.SetBounds(S(20), S(202), S(410), S(30));
                var power = new CheckBox { Text = "Turn on rear bar when applying this profile",
                    Checked = rearState.PowerOn ?? rear.RearPowerEnabled == true };
                power.SetBounds(S(20), S(236), S(410), S(32));
                var apply = Button("Apply", delegate { dialog.DialogResult = DialogResult.OK; });
                var delete = Button("Delete", delegate {
                    int index = list.SelectedIndex;
                    if (index < 0 || MessageBox.Show(dialog, "Delete " + profiles[index].Name + "?",
                        "RGB profiles", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    var next = profiles.ToList();
                    next.RemoveAt(index);
                    try { LightingProfiles.Save(next); }
                    catch (Exception error) { MessageBox.Show(dialog, error.Message); return; }
                    profiles = next;
                    list.Items.RemoveAt(index);
                    name.Clear();
                });
                var save = Button("Save", delegate {
                    var profile = new LightingProfile {
                        Name = name.Text.Trim(), Keyboard = Copy(keyboard, "keyboard"),
                        Rear = Copy(rear, RearLighting.IsMusic(rear.Effect) ? "rear-music" : "rear"),
                        RearOn = power.Checked
                    };
                    int index = profiles.FindIndex(item => string.Equals(item.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
                    var next = profiles.ToList();
                    if (index >= 0) {
                        if (MessageBox.Show(dialog, "Replace " + profile.Name + " with the current lighting?",
                            "RGB profiles", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        next[index] = profile;
                    } else next.Add(profile);
                    try { LightingProfiles.Save(next); }
                    catch (Exception error) { MessageBox.Show(dialog, error.Message); return; }
                    profiles = next;
                    list.Items.Clear();
                    list.Items.AddRange(profiles.Select(item => item.Name).ToArray());
                    list.SelectedIndex = index < 0 ? profiles.Count - 1 : index;
                });
                apply.SetBounds(S(20), S(288), S(130), S(40));
                save.SetBounds(S(160), S(288), S(130), S(40));
                delete.SetBounds(S(300), S(288), S(130), S(40));
                save.Enabled = apply.Enabled = delete.Enabled = false;
                name.TextChanged += delegate { save.Enabled = !string.IsNullOrWhiteSpace(name.Text); };
                list.SelectedIndexChanged += delegate {
                    apply.Enabled = delete.Enabled = list.SelectedIndex >= 0;
                    if (list.SelectedIndex >= 0) {
                        name.Text = profiles[list.SelectedIndex].Name;
                        power.Checked = profiles[list.SelectedIndex].RearOn;
                    }
                };
                list.Items.AddRange(profiles.Select(item => item.Name).ToArray());
                dialog.Controls.AddRange(new Control[] { title, list, nameLabel, name, power, apply, save, delete });
                if (dialog.ShowDialog(this) != DialogResult.OK || list.SelectedIndex < 0) return null;
                var selected = profiles[list.SelectedIndex];
                selected.RearOn = power.Checked;
                return selected;
            }
        }

        async Task ApplyLightingProfile(LightingProfile profile) {
            profile.Validate();
            if (HardwareUnavailable || busy || rearBusy || keyboardPending > 0 || applyingProfile) {
                status.Text = "Lighting is busy. Try applying the profile again.";
                return;
            }
            applyingProfile = true;
            int generation = hardwareGeneration;
            try {
                rearEditTimer.Stop();
                keyboard = Copy(profile.Keyboard, "keyboard");
                KeyboardEffectSelected();
                rear = Copy(profile.Rear, profile.Rear.Action);
                rear.RearPowerEnabled = profile.RearOn;
                RearEdited(false);
                ClearCachedPage("Lighting");
                ShowPage("Lighting");
                if (preview) return;
                lightingTabs.Enabled = false;
                keyboardCardRef.Enabled = rearCardRef.Enabled = false;
                int previousKeyboard = keyboardApplied, previousRear = rearApplied;
                await QueueKeyboard(Copy(keyboard, "keyboard"));
                if (HardwareUnavailable || generation != hardwareGeneration) return;
                if (keyboardApplied == previousKeyboard) {
                    status.Text = "Profile stopped. Keyboard settings could not be confirmed. " + status.Text;
                    return;
                }
                if (profile.RearOn) await RearAction(ApplyRear);
                else await Run(new Request { Action = "rear-off" }, null);
                if (HardwareUnavailable || generation != hardwareGeneration) return;
                if (rearApplied == previousRear) {
                    status.Text = "Keyboard applied. Rear lighting could not be confirmed. " + status.Text;
                    return;
                }
                if (!profile.RearOn) Store.SaveRearOffPreset(rear);
                status.Text = "Applied RGB profile · " + profile.Name;
            } finally {
                applyingProfile = false;
                if (!IsDisposed && lightingTabs != null) {
                    lightingTabs.Enabled = true;
                    keyboardCardRef.Enabled = rearCardRef.Enabled = true;
                }
            }
        }
    }
}
