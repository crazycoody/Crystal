using Client.MirControls;
using Client.MirGraphics;
using Client.MirSounds;

namespace Client.MirScenes.Dialogs
{
    public sealed class KeyboardLayoutDialog : MirImageControl
    {
        public MirImageControl TitleLabel, EnforceButtonChecked;
        public MirLabel PageLabel, EnforceButtonLabel;
        public MirButton CloseButton;

        public MirButton ScrollUpButton, ScrollDownButton, PositionBar;
        public MirButton ResetButton, EnforceButton;

        public List<MirControl> Rows = new List<MirControl>();

        public bool Enforce = true;

        public int TopLine;
        public int LineCount = 16;

        public int PosX = 491, PosMinY = 101, PosMaxY = 344;

        public KeyBind WaitingForBind = null;

        public KeyboardLayoutDialog()
        {
            Index = 119;
            Library = Libraries.Title;
            Movable = true;
            Sort = true;
            Location = Center;

            TitleLabel = new MirImageControl
            {
                //Index = 7,
                Library = Libraries.Title,
                Location = new Point(18, 4),
                Parent = this
            };

            PageLabel = new MirLabel
            {
                Text = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.KeyboardSettings),
                Font = new Font(Settings.FontName, Settings.FontSize + 2, FontStyle.Bold),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                Parent = this,
                Size = new System.Drawing.Size(242, 30),
                Location = new Point(135, 34)
            };

            CloseButton = new MirButton
            {
                HoverIndex = 361,
                Index = 360,
                Location = new Point(489, 3),
                Library = Libraries.Prguse2,
                Parent = this,
                PressedIndex = 362,
                Sound = SoundList.ButtonA,
            };

            CloseButton.Click += (o, e) =>
            {
#if !PORTABLE
                try { CMain.InputKeys.Save(CMain.InputKeys.Keylist); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    MirMessageBox.Show(ex.Message);
                    return;
                }
#endif
                Hide();
            };

            ScrollUpButton = new MirButton
            {
                Index = 197,
                HoverIndex = 198,
                PressedIndex = 199,
                Library = Libraries.Prguse2,
                Parent = this,
                Size = new Size(16, 14),
                Location = new Point(491, 88),
                Sound = SoundList.ButtonA,
                Visible = true
            };

            ScrollUpButton.Click += (o, e) =>
            {
#if PORTABLE
                ScrollTo(TopLine - 1);
#else
                if (TopLine <= 0) return;

                TopLine--;

                UpdateText();
                UpdatePositionBar();
#endif
            };

            ScrollDownButton = new MirButton
            {
                Index = 207,
                HoverIndex = 208,
                Library = Libraries.Prguse2,
                PressedIndex = 209,
                Parent = this,
                Size = new Size(16, 14),
                Location = new Point(491, 363),
                Sound = SoundList.ButtonA,
                Visible = true
            };

            ScrollDownButton.Click += (o, e) =>
            {
#if PORTABLE
                ScrollTo(TopLine + 1);
#else
                if (TopLine + LineCount >= CMain.InputKeys.Keylist.Count + CMain.InputKeys.Keylist.GroupBy(x => x.Group).Select(y => y.First()).Count()) return;

                TopLine++;

                UpdateText();
                UpdatePositionBar();
#endif
            };

            PositionBar = new MirButton
            {
                Index = 205,
                HoverIndex = 206,
                PressedIndex = 206,
                Library = Libraries.Prguse2,
                Location = new Point(491, 101),
                Parent = this,
                Movable = true,
                Sound = SoundList.None,
                Visible = true
            };
            PositionBar.OnMoving += PositionBar_OnMoving;


            ResetButton = new MirButton
            {
                Index = 120,
                HoverIndex = 121,
                PressedIndex = 122,
                Library = Libraries.Title,
                Size = new Size(72, 25),
                Location = new Point(30, 400),
                Parent = this,
                Visible = true,
            };
            ResetButton.Click += (o, e) =>
            {
#if PORTABLE
                var defaults = CMain.InputKeys.DefaultKeylist.ToDictionary(item => item.function, Binding.Read);
                var previous = CMain.InputKeys.Keylist.ToDictionary(item => item, Binding.Read);
                foreach (var key in CMain.InputKeys.Keylist)
                    defaults[key.function].Write(key);
                SaveChanges(previous, null);
#else
                for (int i = 0; i < CMain.InputKeys.Keylist.Count; i++)
                {
                    KeyBind bind = CMain.InputKeys.Keylist[i];
                    KeyBind defaultBind = CMain.InputKeys.DefaultKeylist[i];

                    if (bind.Key != defaultBind.Key || bind.RequireAlt != defaultBind.RequireAlt || bind.RequireCtrl != defaultBind.RequireCtrl || bind.RequireShift != defaultBind.RequireShift || bind.RequireTilde != defaultBind.RequireTilde)
                    {
                        CMain.InputKeys.Keylist[i].Key = defaultBind.Key;
                        CMain.InputKeys.Keylist[i].RequireAlt = defaultBind.RequireAlt;
                        CMain.InputKeys.Keylist[i].RequireCtrl = defaultBind.RequireCtrl;
                        CMain.InputKeys.Keylist[i].RequireShift = defaultBind.RequireShift;
                        CMain.InputKeys.Keylist[i].RequireTilde = defaultBind.RequireTilde;

                        //CMain.Profile.InputKeys.Save(CMain.Profile.InputKeys.Keylist[i]);
                    }
                }

                UpdateText();

                MirMessageBox messageBox = new MirMessageBox(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.KeyboardSettingsResetDefault), MirMessageBoxButtons.OK);
                messageBox.Show();
#endif
            };

            EnforceButton = new MirButton
            {
                Visible = true,
                Index = 1346,
                Library = Libraries.Prguse,
                Sound = SoundList.ButtonA,
                Parent = this,
                Location = new Point(105, 406)
            };
            EnforceButton.Click += EnforceButton_Click;

            EnforceButtonChecked = new MirImageControl()
            {
                Visible = Enforce,
                Index = 1347,
                Library = Libraries.Prguse,
                Parent = this,
                NotControl = true,
                Location = new Point(105, 406)
            };

            EnforceButtonLabel = new MirLabel
            {
                Visible = true,
                NotControl = true,
                Parent = this,
                Location = new Point(120, 404),
                AutoSize = true,
                Text = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.AssignRuleStrict)
            };

#if PORTABLE
            // The same sequence drives the viewport and both ends of the scroll track.
            foreach (var group in CMain.InputKeys.Keylist.OrderBy(key => key.Group).ThenBy(key => key.Description).GroupBy(key => key.Group))
            {
                lines.Add((group.Key, null));
                foreach (var key in group) lines.Add((group.Key, key));
            }
            KeyboardArt.Attach(this);
            MouseWheel += ScrollWheel;
            foreach (var child in Controls) child.MouseWheel += ScrollWheel;
            VisibleChanged += (_, _) =>
            {
                if (!Visible) CancelCapture();
            };
#endif
            UpdateText();
        }

#if PORTABLE
        private readonly List<(string Group, KeyBind Bind)> lines = new();
        internal int MaxTopLine => Math.Max(0, lines.Count - LineCount);
        internal int TotalLines => lines.Count;
        internal string StatusText { get; private set; } = "";
        internal bool StatusWarning { get; private set; }
        private static bool Chinese => Settings.Language == "Chinese";

        private void ScrollWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            int steps = e.Delta / SystemInformation.MouseWheelScrollDelta;
            ScrollTo(TopLine - (steps == 0 ? Math.Sign(e.Delta) : 3 * steps));
        }

        private void ScrollTo(int top)
        {
            if (WaitingForBind != null) CancelCapture();
            top = Math.Clamp(top, 0, MaxTopLine);
            if (TopLine == top)
            {
                UpdatePositionBar();
                return;
            }
            TopLine = top;
            UpdateText();
        }

        internal void ToggleCapture(KeyBind key)
        {
            if (!Visible) return;
            bool cancel = WaitingForBind == key;
            CancelCapture();
            if (cancel) return;
            WaitingForBind = key;
            StatusText = Chinese ? "按下新组合键     ·     Esc 取消     ·     Delete 清除绑定"
                : "Press a new shortcut     ·     Esc to cancel     ·     Delete to unbind";
            Redraw();
        }

        private void CancelCapture()
        {
            WaitingForBind = null;
            StatusText = "";
            StatusWarning = false;
            Redraw();
        }

        // Restore in place on a failed write. Rows and gameplay controls refer to the same KeyBind objects.
        private readonly record struct Binding(Keys Key, byte Alt, byte Ctrl, byte Shift, byte Tilde)
        {
            internal static Binding Read(KeyBind key) =>
                new(key.Key, key.RequireAlt, key.RequireCtrl, key.RequireShift, key.RequireTilde);

            internal void Write(KeyBind key)
            {
                key.Key = Key;
                key.RequireAlt = Alt;
                key.RequireCtrl = Ctrl;
                key.RequireShift = Shift;
                key.RequireTilde = Tilde;
            }
        }

        private static bool Overlaps(KeyBind a, KeyBind b)
        {
            if (a.function == b.function || a.Key == Keys.None || a.Key != b.Key) return false;
            // Tab intentionally picks up an item and shows loot labels.
            if (a.Key == Keys.Tab && (a.function is KeybindOptions.Pickup or KeybindOptions.DropView)
                && (b.function is KeybindOptions.Pickup or KeybindOptions.DropView)) return false;

            static bool Compatible(byte x, byte y) => x == 2 || y == 2 || x == y;
            return Compatible(a.RequireAlt, b.RequireAlt) && Compatible(a.RequireCtrl, b.RequireCtrl)
                && Compatible(a.RequireShift, b.RequireShift) && Compatible(a.RequireTilde, b.RequireTilde);
        }

        internal static KeyBind FindConflict(KeyBind binding) =>
            CMain.InputKeys.Keylist.FirstOrDefault(key => Overlaps(binding, key));

        private void SaveChanges(Dictionary<KeyBind, Binding> previous, KeyBind changed)
        {
            CancelCapture();
            try
            {
                CMain.InputKeys.Save(CMain.InputKeys.Keylist);
            }
            catch (Exception ex)
            {
                foreach (var pair in previous) pair.Value.Write(pair.Key);
                Console.Error.WriteLine($"Cannot save keyboard settings: {ex.Message}");
                StatusWarning = true;
                StatusText = Chinese ? "保存失败，已恢复原设置。请检查目录写入权限。"
                    : "Save failed. Previous bindings restored. Check folder permissions.";
                UpdateText();
                return;
            }

            if (changed == null) Settings.SkillMode = false;
            SkillArt.RefreshBindings(GameScene.Scene);
            if (changed == null)
                StatusText = Chinese ? "已恢复并保存默认快捷键" : "Default shortcuts restored and saved";
            else if (FindConflict(changed) is { } other)
            {
                StatusWarning = true;
                StatusText = Chinese ? $"已保存，按键冲突。此组合也可能触发「{other.Description}」"
                    : $"Saved. Shortcut conflict with {other.Description}";
            }
            else
                StatusText = Chinese ? "快捷键已保存" : "Shortcut saved";
            UpdateText();
        }
#endif

        private void EnforceButton_Click(object sender, EventArgs e)
        {
            Enforce = !Enforce;

#if PORTABLE
            CancelCapture();
#else
            EnforceButtonChecked.Visible = Enforce;

            if (Enforce) EnforceButtonLabel.Text = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.AssignRuleStrict);
            else EnforceButtonLabel.Text = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.AssignRuleRelaxed);
#endif
        }

        public void UpdateText()
        {
#if PORTABLE
            bool hoveredRow = MouseControl != null &&
                (Rows.Contains(MouseControl) || Rows.Contains(MouseControl.Parent));
#endif
            foreach (MirControl t in Rows)
                t.Dispose();

            Rows.Clear();

#if PORTABLE
            TopLine = Math.Clamp(TopLine, 0, MaxTopLine);
            for (int i = TopLine; i < Math.Min(lines.Count, TopLine + LineCount); i++)
            {
                var (group, binding) = lines[i];
                MirControl row = binding == null ? new KeybindHeadingRow(group) : new KeybindRow(binding.function);
                row.Parent = this;
                row.MouseWheel += ScrollWheel;
                if (row is KeybindRow item) item.CurrentBindButton.MouseWheel += ScrollWheel;
                KeyboardArt.Row(this, row, i - TopLine);
                Rows.Add(row);
            }
            UpdatePositionBar();
            // Disposal clears MouseControl. Retarget it even when the pointer is stationary
            // so subsequent trackpad events and clicks still reach the newly visible rows.
            if (hoveredRow && ActiveControl == null && IsMouseOver(CMain.MPoint))
                OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, CMain.MPoint.X, CMain.MPoint.Y, 0));
#else
            var orderedList = CMain.InputKeys.Keylist.OrderBy(x => x.Group).ThenBy(x => x.Description).ToList();

            string currentGroup = "";
            int groupCount = 0;

            for (int i = 0; i < orderedList.Count; i++)
            {
                if (i < TopLine) continue;

                int y = (18 * (i - TopLine)) + (groupCount * 30);

                if (y > 260) break;

                if (currentGroup != orderedList[i].Group)
                {
                    Rows.Add(new KeybindHeadingRow(orderedList[i].Group)
                    {
                        Parent = this,
                        Location = new Point(15, 90 + y),
                        Visible = true,
                        Size = new Size(400, 40)
                    });

                    groupCount++;
                    currentGroup = orderedList[i].Group;
                }

                y = (18 * (i - TopLine)) + (groupCount * 30);

                if (y > 260) break;

                Rows.Add(new KeybindRow(orderedList[i].function)
                {
                    Parent = this,
                    Location = new Point(20, 90 + y),
                    Visible = true,
                    Size = new Size(460, 15)
                });
            }
#endif
        }

        private void UpdatePositionBar()
        {
#if PORTABLE
            PositionBar.Visible = MaxTopLine > 0;
            ScrollUpButton.Enabled = TopLine > 0;
            ScrollDownButton.Enabled = TopLine < MaxTopLine;
            int offset = (int)Math.Round((PosMaxY - PosMinY) * (double)TopLine / Math.Max(1, MaxTopLine));
            PositionBar.Location = new Point(PosX, PosMinY + offset);
#else
            if (CMain.InputKeys.Keylist.Count <= LineCount)
            {
                PositionBar.Visible = false;
                return;
            }

            PositionBar.Visible = true;

            int interval = (PosMaxY - PosMinY) / (CMain.InputKeys.Keylist.Count - LineCount);

            int x = PosX;
            int y = PosMinY + (TopLine * interval);

            if (y >= PosMaxY) y = PosMaxY;
            if (y <= PosMinY) y = PosMinY;


            PositionBar.Location = new Point(x, y);
#endif
        }

        private void PositionBar_OnMoving(object sender, MouseEventArgs e)
        {
#if PORTABLE
            int offset = Math.Clamp(PositionBar.Location.Y, PosMinY, PosMaxY) - PosMinY;
            ScrollTo((int)Math.Round(offset * (double)MaxTopLine / Math.Max(1, PosMaxY - PosMinY)));
#else
            int x = PosX;
            int y = PositionBar.Location.Y;

            if (y >= PosMaxY) y = PosMaxY;
            if (y <= PosMinY) y = PosMinY;

            int location = y - PosMinY;
            int interval = (PosMaxY - PosMinY) / (CMain.InputKeys.Keylist.Count - LineCount);

            double yPoint = (double)location / interval;

            TopLine = Convert.ToInt16(Math.Floor(yPoint));

            PositionBar.Location = new Point(x, y);

            UpdateText();
#endif
        }

        public void CheckNewInput(KeyEventArgs e)
        {
#if PORTABLE
            if (!Visible || WaitingForBind == null) return;
            e.Handled = true;
            if (e.KeyCode == Keys.Escape)
            {
                CancelCapture();
                return;
            }
            if (e.KeyCode is Keys.LWin or Keys.RWin) return;
            if ((e.KeyCode == Keys.Enter && e.Alt) || (e.KeyCode == Keys.Insert && e.Control))
            {
                CancelCapture();
                StatusWarning = true;
                StatusText = Chinese ? "此组合键已由系统或游戏保留，请选择其他按键。" : "Reserved shortcut. Choose a different key.";
                return;
            }
#endif
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Oem8 || e.KeyCode == Keys.None) return;

            KeyBind bind = CMain.InputKeys.Keylist.Single(x => x.function == WaitingForBind.function);

#if PORTABLE
            var previous = new Dictionary<KeyBind, Binding> { [bind] = Binding.Read(bind) };
#endif

            if (e.KeyCode == Keys.Delete)
            {
                bind.Key = Keys.None;
                bind.RequireAlt = bind.RequireShift = bind.RequireCtrl = bind.RequireTilde = 2;
            }
            else
            {
                bind.Key = e.KeyCode;
#if PORTABLE
                bind.RequireAlt = (byte)(e.Alt || CMain.Alt ? 1 : Enforce ? 0 : 2);
                bind.RequireShift = (byte)(e.Shift || CMain.Shift ? 1 : Enforce ? 0 : 2);
                bind.RequireCtrl = (byte)(e.Control || CMain.Ctrl ? 1 : Enforce ? 0 : 2);
#else
                bind.RequireAlt = (byte)(CMain.Alt ? 1 : Enforce ? 0 : 2);
                bind.RequireShift = (byte)(CMain.Shift ? 1 : Enforce ? 0 : 2);
                bind.RequireCtrl = (byte)(CMain.Ctrl ? 1 : Enforce ? 0 : 2);
#endif
                bind.RequireTilde = (byte)(CMain.Tilde ? 1 : Enforce ? 0 : 2);
            }

#if PORTABLE
            SaveChanges(previous, bind);
#else
            WaitingForBind = null;
            UpdateText();
#endif
        }
    }

    public sealed class KeybindRow : MirControl
    {
        public MirLabel BindName, DefaultBind;
        public MirButton CurrentBindButton;

        public KeyBind KeyBind;

        public KeybindRow(KeybindOptions option)
        {
            KeyBind defaultBind = CMain.InputKeys.DefaultKeylist.Single(x => x.function == option);
            KeyBind currentBind = CMain.InputKeys.Keylist.Single(x => x.function == option);

            KeyBind = currentBind;

            BindName = new MirLabel
            {
                Parent = this,
                Size = new Size(200, 15),
                Location = new Point(0, 0),
                Text = defaultBind.Description,
                Visible = true
            };

            DefaultBind = new MirLabel
            {
                Parent = this,
                Size = new Size(100, 15),
                Location = new Point(200, 0),
                Text = CMain.InputKeys.GetKey(option, true),
                Visible = true
            };

            CurrentBindButton = new MirButton
            {
                Parent = this,
                Text = string.Format("  {0}", CMain.InputKeys.GetKey(option, false)),
                Location = new Point(340, 0),
                Size = new Size(120, 16),
                Visible = true,
                Index = 190,
                Library = Libraries.Prguse2,
                HoverIndex = 191,
                PressedIndex = 192
            };
            CurrentBindButton.Click += (o, e) =>
            {
#if PORTABLE
                (Parent as KeyboardLayoutDialog)?.ToggleCapture(KeyBind);
#else
                if (GameScene.Scene.KeyboardLayoutDialog.WaitingForBind != null)
                {
                    GameScene.Scene.KeyboardLayoutDialog.WaitingForBind = null;
                    GameScene.Scene.KeyboardLayoutDialog.UpdateText();
                    return;
                }

                GameScene.Scene.KeyboardLayoutDialog.WaitingForBind = KeyBind;

                ((MirButton)o).Text = string.Format("  {0}", "????");
                ((MirButton)o).Index = 192;
                ((MirButton)o).HoverIndex = 192;
                ((MirButton)o).PressedIndex = 192;
#endif
            };

        }
    }

    public sealed class KeybindHeadingRow : MirControl
    {
        public MirImageControl BulletImage, SpacerImage;
        public MirLabel BulletLabel;

        public KeybindHeadingRow(string groupName)
        {
            BulletImage = new MirImageControl
            {
                Parent = this,
                Index = 201,
                Library = Libraries.Prguse2,
                Size = new Size(8, 6),
                Location = new Point(10, 10),
                Visible = true
            };

            BulletLabel = new MirLabel
            {
                Parent = this,
                Text = groupName,
                Size = new Size(100, 20),
                Location = new Point(20, 5),
                Font = new Font(Settings.FontName, Settings.FontSize + 1, FontStyle.Bold),
                Visible = true
            };

            SpacerImage = new MirImageControl
            {
                Parent = this,
                Index = 202,
                Library = Libraries.Prguse2,
                Size = new Size(3, 464),
                Location = new Point(0, 25),
                Visible = true
            };
        }
    }

}
