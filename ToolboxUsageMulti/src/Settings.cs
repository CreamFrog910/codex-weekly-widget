using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexWeeklyWidget
{
    internal sealed class WidgetSettings
    {
        internal static readonly WidgetSettings Default = new WidgetSettings(WidgetText.Korean, Color.FromArgb(15, 21, 38));
        internal readonly WidgetText Language;
        internal readonly Color Background;
        internal string Hex => "#" + (Background.ToArgb() & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

        internal WidgetSettings(WidgetText language, Color background)
        {
            Language = language;
            Background = Color.FromArgb(255, background);
        }
    }

}
