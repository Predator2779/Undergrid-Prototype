using System;

namespace Undergrid.Expedition
{
    /// <summary>Описывает строку задания и доступное действие в текущем меню.</summary>
    internal readonly struct AssignmentRow
    {
        internal readonly string Title, Detail, Button;
        internal readonly Action Apply;
        internal readonly bool Tracked;

        internal AssignmentRow(string title, string detail, string button, Action apply, bool tracked)
        {
            Title = title;
            Detail = detail;
            Button = button;
            Apply = apply;
            Tracked = tracked;
        }
    }
}
