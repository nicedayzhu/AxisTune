using System;
using System.Windows;
using System.Windows.Media;

namespace AxisTune
{
    internal static class Theme
    {
        // Background, surface and chart are intentionally neutral. Blue always means
        // an interaction or the proposed correction, never a measured input.
        static readonly string[,] Palette = {
            {"Page","#F4F5F8","#14161A"}, {"Surface","#FFFFFF","#1F2228"},
            {"Raised","#FFFFFF","#2C3038"}, {"Text","#1C2029","#F0F2F6"},
            {"Subtle","#586172","#ABB3C2"}, {"Muted","#667084","#979FB1"},
            {"Line","#DFE3EA","#343942"}, {"Hover","#EEF0F5","#323641"},
            {"Pressed","#E7EAF2","#404653"}, {"GridBg","#F9FAFC","#191C21"},
            {"GridLine","#E9ECF2","#252931"}, {"GridAxis","#C2C9D8","#434A58"},
            {"Blue","#4055D5","#8D9BFF"}, {"Strong","#3347C6","#ACB6FF"},
            {"Fill","#4055D5","#5267DE"}, {"FillHover","#3146C5","#6075ED"},
            {"FillPressed","#283DB8","#4153CB"}, {"Tint","#EEF1FF","#303751"},
            {"Dot","#AA5F0E","#F5B667"}, {"Ok","#1B8059","#55CB9A"},
            {"Danger","#B32F3D","#FF8490"}, {"Track","#D9DEEA","#444A57"},
            {"Backdrop","#550C142B","#9507090E"}, {"Ghost","#B5BECF","#616B80"},
            {"Transparent","#00000000","#00000000"}
        };
        public static void Set(FrameworkElement parent, bool dark)
        {
            for (int i = 0; i < Palette.GetLength(0); i++)
            {
                var color = (Color)ColorConverter.ConvertFromString(Palette[i, dark ? 2 : 1]);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                parent.Resources[Palette[i, 0]] = brush;
            }
        }
    }
}
