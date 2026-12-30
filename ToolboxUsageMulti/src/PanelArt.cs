using System;
using System.Drawing;

namespace CodexWeeklyWidget
{
    internal static class PanelArt
    {
        internal static string Name(BarSpec bar) => !bar.Google?"Codex":bar.Other?"Claude + GPT":"Gemini";
        internal static string ModelTitle(string model)
        {
            switch(model)
            {
                case "gemini-4-carbon-high":return "Gemini Carbon High";
                case "gemini-4-carbon-medium":return "Gemini Carbon Medium";
                case "gemini-4-carbon-low":return "Gemini Carbon Low";
                default:return model;
            }
        }

        // This artwork is already in physical pixels. Per-monitor awareness prevents OS stretching.
        internal static int RowStep(bool mini)=>mini?16:50;
        internal static int Edge(bool mini) => mini?5:6;
        internal static int RowAt(bool mini,int count,int y)=>
            Math.Max(0,Math.Min(count-1,(y-Edge(mini))/RowStep(mini)));
        internal static Size SizeAt(bool mini,int dpi,int count)
        {
            if(count<1 || count>Prefs.Limit)throw new ArgumentOutOfRangeException(nameof(count));
            var unit=mini?Skin.FoldSize:Skin.FullSize;
            return new Size(unit.Width,unit.Height+(count-1)*RowStep(mini));
        }
        internal static Rectangle FoldAt(int row)=>new Rectangle(7,6+row*RowStep(false),26,24);
        internal static Rectangle GripAt(int row)=>new Rectangle(7,30+row*RowStep(false),26,21);
        internal static Skin Create(Prefs p)=>new Skin(new WidgetSettings(p.English?WidgetText.English:WidgetText.Korean,p.Background));

        internal static Bitmap Render(Prefs p,bool mini,bool hot,int hoverRow,Sample[] samples,DateTimeOffset now,
            int dpi=96,Skin skin=null,int insertion=-1)
        {
            if(samples==null || samples.Length!=p.Bars.Count)
                throw new ArgumentException("Expected one observation per bar.",nameof(samples));
            if(skin==null)
            {
                using(var temporary=Create(p))
                    return Render(p,mini,hot,hoverRow,samples,now,dpi,temporary,insertion);
            }
            return skin.DrawView(p,mini,hot,hoverRow,samples,now,insertion);
        }
    }
}
