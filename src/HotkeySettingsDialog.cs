// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WindowDockHub
{
    public class HotkeySettingsDialog : ChatDialogBase
    {
        private readonly WindowDockManager _manager;
        private readonly Action _onRebind;
        private readonly List<HotkeyBindingConfig> _working;
        private readonly Dictionary<string, Button> _buttons = new Dictionary<string, Button>();
        private readonly TextBlock _notice;
        private string _capturingActionId;

        public HotkeySettingsDialog(WindowDockManager manager, Action onRebind)
            : base(L.T("hk.title"), 480, 490, manager.IsDarkTheme, !manager.IsLowOverheadMode)
        {
            _manager = manager;
            _onRebind = onRebind;
            _working = new List<HotkeyBindingConfig>();

            List<HotkeyBindingConfig> src = manager.Config.Hotkeys;
            if (src == null || src.Count == 0) src = DockConfig.CreateDefaultHotkeys();
            for (int i = 0; i < src.Count; i++)
            {
                _working.Add(new HotkeyBindingConfig(src[i].ActionId, src[i].Modifiers, src[i].KeyName));
            }

            StackPanel root = new StackPanel();

            TextBlock hint = new TextBlock();
            hint.Text = L.T("hk.hint");
            hint.FontSize = 12;
            hint.Foreground = Palette.Minor;
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(hint);

            Border card = new Border();
            card.Background = Palette.Muted;
            card.BorderBrush = Palette.Divider;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(14, 10, 14, 10);

            StackPanel list = new StackPanel();
            for (int i = 0; i < _working.Count; i++)
            {
                HotkeyBindingConfig b = _working[i];
                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 5, 0, 5);
                row.LastChildFill = true;

                Button btn = UiFactory.PillButton(FormatBinding(b), Palette, false, false);
                btn.MinWidth = 120;
                btn.Height = 30;
                btn.FontSize = 12;
                string aid = b.ActionId;
                btn.Click += delegate(object s, RoutedEventArgs e)
                {
                    BeginCapture(aid);
                };
                _buttons[aid] = btn;
                DockPanel.SetDock(btn, Dock.Right);
                row.Children.Add(btn);

                TextBlock lbl = new TextBlock();
                lbl.Text = HotkeyManager.GetActionLabel(aid);
                lbl.FontSize = 13;
                lbl.Foreground = Palette.Ink;
                lbl.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(lbl);

                list.Children.Add(row);
            }
            card.Child = list;
            root.Children.Add(card);

            Border radialNote = new Border();
            radialNote.Background = Palette.Muted;
            radialNote.BorderBrush = Palette.Divider;
            radialNote.BorderThickness = new Thickness(1);
            radialNote.CornerRadius = new CornerRadius(10);
            radialNote.Padding = new Thickness(12, 8, 12, 8);
            radialNote.Margin = new Thickness(0, 10, 0, 8);
            TextBlock rn = new TextBlock();
            rn.Text = L.T("hk.radial_note");
            rn.FontSize = 12;
            rn.Foreground = Palette.Minor;
            radialNote.Child = rn;
            root.Children.Add(radialNote);

            _notice = new TextBlock();
            _notice.FontSize = 12;
            _notice.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
            _notice.TextWrapping = TextWrapping.Wrap;
            _notice.MinHeight = 18;
            _notice.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(_notice);

            DockPanel footer = new DockPanel();
            footer.LastChildFill = false;

            Button resetBtn = UiFactory.PillButton(L.T("common.reset_default"), Palette, false, false);
            resetBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _capturingActionId = null;
                _working.Clear();
                List<HotkeyBindingConfig> defs = DockConfig.CreateDefaultHotkeys();
                for (int i = 0; i < defs.Count; i++)
                {
                    _working.Add(defs[i]);
                    Button b;
                    if (_buttons.TryGetValue(defs[i].ActionId, out b))
                        b.Content = FormatBinding(defs[i]);
                }
                _notice.Text = string.Empty;
            };
            DockPanel.SetDock(resetBtn, Dock.Left);
            footer.Children.Add(resetBtn);

            Button cancelBtn = UiFactory.PillButton(L.T("common.cancel"), Palette, false, false);
            cancelBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            DockPanel.SetDock(cancelBtn, Dock.Right);
            footer.Children.Add(cancelBtn);

            Button saveBtn = UiFactory.PillButton(L.T("common.save"), Palette, true, false);
            saveBtn.Margin = new Thickness(0, 0, 8, 0);
            saveBtn.Click += OnSave;
            DockPanel.SetDock(saveBtn, Dock.Right);
            footer.Children.Add(saveBtn);

            root.Children.Add(footer);
            BodyPresenter.Content = root;

            PreviewKeyDown += OnCaptureKeyDown;
        }

        private static string FormatBinding(HotkeyBindingConfig b)
        {
            if (b == null || string.IsNullOrEmpty(b.KeyName)) return "-";
            string kn = HotkeyManager.FormatKeyDisplay(b.KeyName);
            return string.IsNullOrEmpty(b.Modifiers) ? kn : (b.Modifiers + " + " + kn);
        }

        private void BeginCapture(string actionId)
        {
            _capturingActionId = actionId;
            _notice.Text = string.Empty;
            foreach (KeyValuePair<string, Button> kv in _buttons)
            {
                if (kv.Key == actionId)
                    kv.Value.Content = L.T("hk.press_key");
                else
                {
                    HotkeyBindingConfig cur = FindBinding(kv.Key);
                    kv.Value.Content = FormatBinding(cur);
                }
            }
        }

        private HotkeyBindingConfig FindBinding(string actionId)
        {
            for (int i = 0; i < _working.Count; i++)
            {
                if (_working[i].ActionId == actionId) return _working[i];
            }
            return null;
        }

        private void OnCaptureKeyDown(object sender, KeyEventArgs e)
        {
            if (string.IsNullOrEmpty(_capturingActionId)) return;
            Key key = (e.Key == Key.System) ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                e.Handled = true;
                string prev = _capturingActionId;
                _capturingActionId = null;
                Button b;
                if (_buttons.TryGetValue(prev, out b)) b.Content = FormatBinding(FindBinding(prev));
                return;
            }
            if (key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftCtrl || key == Key.RightCtrl ||
                key == Key.LeftShift || key == Key.RightShift ||
                key == Key.LWin || key == Key.RWin)
            {
                e.Handled = true;
                return;
            }

            ModifierKeys mods = Keyboard.Modifiers;
            if (mods == ModifierKeys.None)
            {
                e.Handled = true;
                return;
            }

            e.Handled = true;
            string modStr = HotkeyManager.FormatModifiers(mods);
            string keyName = key.ToString();

            // Conflict check
            for (int i = 0; i < _working.Count; i++)
            {
                HotkeyBindingConfig other = _working[i];
                if (other.ActionId == _capturingActionId) continue;
                if (string.Equals(other.Modifiers, modStr, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(other.KeyName, keyName, StringComparison.OrdinalIgnoreCase))
                {
                    _notice.Text = L.F("hk.conflict", modStr + " + " + HotkeyManager.FormatKeyDisplay(keyName), HotkeyManager.GetActionLabel(other.ActionId));
                    return;
                }
            }

            HotkeyBindingConfig target = FindBinding(_capturingActionId);
            if (target != null)
            {
                target.Modifiers = modStr;
                target.KeyName = keyName;
                Button btn;
                if (_buttons.TryGetValue(_capturingActionId, out btn))
                    btn.Content = FormatBinding(target);
            }
            _capturingActionId = null;
            _notice.Text = string.Empty;
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            _manager.Config.Hotkeys = new List<HotkeyBindingConfig>(_working);
            _manager.SaveConfigChanges();
            if (_onRebind != null) _onRebind();
            Close();
        }
    }
}
