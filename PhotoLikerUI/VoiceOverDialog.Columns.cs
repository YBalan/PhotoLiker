using System.Windows.Forms.VisualStyles;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The two columns that hold the words a line is translated from, Said (what was heard in the video) and Recorded (what the person said into the microphone): each has a box in its heading that turns the
    /// column off. An off column is greyed and cannot be typed in, and the translation does not read it (a line with nothing in Said is translated from Recorded, see <see cref="Script.SourceOf"/>).
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        /// <summary>The width at the left of a heading that is the box.</summary>
        private const int HeaderBoxWidth = 24;

        private readonly ContextMenuStrip _columnMenu = new();
        private readonly ToolStripMenuItem _columnUseItem = new();
        private string _columnMenuFor = "Text";

        private static bool IsSwitchColumn(string? name) => name is "Text" or "Recorded";

        /// <summary>Whether the words of the column are used when the lines are translated (a column that is turned off is not).</summary>
        internal bool ColumnUsed(string column) => column == "Text" ? _script?.SaidOff != true : _script?.RecordedOff != true;

        private void ConfigureColumnSwitches()
        {
            foreach (var name in new[] { "Text", "Recorded" })
                ScriptGrid.Columns[name]!.HeaderCell.Style.Padding = new Padding(HeaderBoxWidth, 0, 0, 0); // the box is painted in the room left at the left of the words

            ScriptGrid.Columns["Text"]!.ToolTipText = VoiceOverStrings.HintTextColumn;
            _columnUseItem.Text = VoiceOverStrings.MenuUseColumn;
            _columnUseItem.Click += (_, _) => SetColumnUsed(_columnMenuFor, !ColumnUsed(_columnMenuFor));
            _columnMenu.Items.Add(_columnUseItem);
            ScriptGrid.CellPainting += PaintColumnHeader;
            ScriptGrid.ColumnHeaderMouseClick += (_, e) =>
            {
                var name = ScriptGrid.Columns[e.ColumnIndex].Name;
                if (!IsSwitchColumn(name))
                    return;

                if (e.Button == MouseButtons.Left && InHeaderBox(e.X))
                {
                    SetColumnUsed(name, !ColumnUsed(name));
                }
                else if (e.Button == MouseButtons.Right)
                {
                    _columnMenuFor = name;
                    _columnUseItem.Checked = ColumnUsed(name);
                    _columnUseItem.Enabled = !IsRunning && _script is not null;
                    _columnMenu.Renderer = _dark ? new DarkToolStripRenderer() : new ToolStripProfessionalRenderer();
                    _columnMenu.BackColor = _dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBack;
                    _columnMenu.ForeColor = _dark ? ThemeManager.DarkFore : ThemeManager.LightFore;
                    _columnMenu.Show(Cursor.Position);
                }
            };
        }

        /// <summary>Whether a click at this distance from the left of a heading is on its box.</summary>
        internal static bool InHeaderBox(int x) => x >= 0 && x < HeaderBoxWidth;

        // The heading as the grid paints it, with the box of the column at the left (ticked while the column is used)
        private void PaintColumnHeader(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0 || e.Graphics is not { } graphics || !IsSwitchColumn(ScriptGrid.Columns[e.ColumnIndex].Name))
                return;

            e.Paint(e.CellBounds, e.PaintParts);
            var used = ColumnUsed(ScriptGrid.Columns[e.ColumnIndex].Name);
            var enabled = _script is not null && !IsRunning;
            var state = used ? (enabled ? CheckBoxState.CheckedNormal : CheckBoxState.CheckedDisabled) : (enabled ? CheckBoxState.UncheckedNormal : CheckBoxState.UncheckedDisabled);
            var size = CheckBoxRenderer.GetGlyphSize(graphics, state);
            CheckBoxRenderer.DrawCheckBox(graphics, new Point(e.CellBounds.Left + (HeaderBoxWidth - size.Width) / 2, e.CellBounds.Top + (e.CellBounds.Height - size.Height) / 2), state);
            e.Handled = true;
        }

        /// <summary>Turns the column Said or Recorded on or off. It can be taken back (Undo), and is kept with the script.</summary>
        /// <returns>False when nothing could be done: there is no script, a step is working, or the column is not one of the two.</returns>
        internal bool SetColumnUsed(string column, bool used)
        {
            if (_script is not { } script || IsRunning || !IsSwitchColumn(column))
                return false;

            if (ColumnUsed(column) == used)
                return true;

            CommitTyping();
            PushSnapshot();
            if (column == "Text")
                script.SaidOff = !used;
            else
                script.RecordedOff = !used;

            SaveScript();
            ApplyColumnUse();
            UpdateEnabled();
            SetStatus(string.Format(used ? VoiceOverStrings.StatusColumnUsedFormat : VoiceOverStrings.StatusColumnOffFormat, ScriptGrid.Columns[column]?.HeaderText));
            return true;
        }

        /// <summary>Shows the two columns as the script says: a column that is off is grey and read only, the heading's box is ticked or not.</summary>
        private void ApplyColumnUse()
        {
            var grey = _dark ? Color.FromArgb(125, 125, 132) : SystemColors.GrayText;
            var back = _dark ? Color.FromArgb(40, 40, 44) : Color.FromArgb(236, 236, 238);
            foreach (var name in new[] { "Text", "Recorded" })
            {
                var column = ScriptGrid.Columns[name];
                if (column is null)
                    continue;

                var used = ColumnUsed(name);
                column.DefaultCellStyle.ForeColor = used ? Color.Empty : grey;
                column.DefaultCellStyle.BackColor = used ? Color.Empty : back;
                column.DefaultCellStyle.SelectionForeColor = used ? Color.Empty : grey;
                column.ReadOnly = !used || IsRunning; // not typed in while it is off (the grid as a whole is read only while a step works)
            }

            ScriptGrid.Invalidate();
        }
    }
}
