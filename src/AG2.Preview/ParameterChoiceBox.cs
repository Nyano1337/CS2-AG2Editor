namespace AG2.Preview;

internal sealed class ParameterChoiceBox : ComboBox
{
    public ParameterChoiceBox(string[] values, string current, bool allowCustom)
    {
        Width = 225;
        DropDownStyle = allowCustom ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        BackColor = Color.FromArgb(24, 30, 40);
        ForeColor = Color.Gainsboro;
        MaxDropDownItems = 10;
        Items.AddRange(values);
        SelectedItem = current;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(selected ? Color.FromArgb(48, 69, 94) : BackColor);
        e.Graphics.FillRectangle(background, e.Bounds);
        if (e.Index >= 0)
        {
            var value = Items[e.Index] as string ?? "";
            var bounds = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, value.Length == 0 ? "（空）" : value, e.Font, bounds, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        e.DrawFocusRectangle();
    }
}
