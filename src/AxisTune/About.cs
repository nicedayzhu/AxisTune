using AxisTune.Core;
using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AxisTune
{
    public partial class MainWindow
    {
        static ImageBrush Artwork(string resource)
        {
            var uri = new Uri("pack://application:,,,/AxisTune;component/Resources/" + resource);
            var image = new BitmapImage(uri);
            image.Freeze();
            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            return brush;
        }

        Button AboutLink(string name, string url, string icon = null, bool compact = false)
        {
            // Destinations are fixed in the application, independent of the release feed.
            var link = ActionButton(name, () => Launch(url), compact ? "Tool" : "Btn");
            link.ToolTip = url;
            AutomationProperties.SetName(link, name);
            AutomationProperties.SetHelpText(link, "在浏览器中打开 " + url);
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            if (icon != null)
            {
                label.Children.Add(new Border
                {
                    Width = 23, Height = 23, CornerRadius = new CornerRadius(6),
                    Background = Artwork(icon), Margin = new Thickness(0, 0, 9, 0)
                });
            }
            label.Children.Add(new TextBlock
            {
                Text = name, VerticalAlignment = VerticalAlignment.Center,
                FontSize = compact ? 13 : 14, FontWeight = icon != null ? FontWeights.SemiBold : FontWeights.Normal
            });
            var arrow = new Path
            {
                Data = Geometry.Parse("M1 9 L9 1 M2 1 H9 V8"), StrokeThickness = 1.3,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0)
            };
            arrow.SetResourceReference(Shape.StrokeProperty, "Muted");
            label.Children.Add(arrow);
            link.Content = label;
            link.Height = compact ? 34 : icon == null ? 39 : 48;
            link.Padding = new Thickness(compact ? 8 : 10, 0, compact ? 8 : 10, 0);
            return link;
        }

        void AboutRow(params Button[] links)
        {
            var row = new UniformGrid { Rows = 1, Columns = links.Length, Margin = new Thickness(-5, 0, -5, 0) };
            foreach (var link in links)
            {
                link.Margin = new Thickness(5, 0, 5, 0);
                row.Children.Add(link);
            }
            Body.Children.Add(row);
        }

        void ShowAbout()
        {
            Panel("开发者与赞助");
            var identity = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 1, 0, 2) };
            var avatar = new Ellipse { Width = 54, Height = 54, Fill = Artwork("Author.jpg"), Margin = new Thickness(0, 0, 14, 0) };
            AutomationProperties.SetName(avatar, "开发者头像");
            identity.Children.Add(avatar);
            var channels = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            channels.Children.Add(AboutLink("GitHub", "https://github.com/nicedayzhu", compact: true));
            channels.Children.Add(AboutLink("哔哩哔哩", "https://space.bilibili.com/1405728", compact: true));
            DockPanel.SetDock(channels, Dock.Right);
            identity.Children.Add(channels);
            var creator = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            creator.Children.Add(new TextBlock { Text = "nicedayzhu", FontSize = 18, FontWeight = FontWeights.SemiBold });
            creator.Children.Add(Paragraph("设计与开发", 0, "Muted", 13));
            identity.Children.Add(creator);
            Body.Children.Add(identity);

            Divider();
            Subtitle(Program.ProductName);
            BodyText("开源鼠标角度校准工具，使用 Raw Accel 官方驱动接口。", 12, "Subtle", 13);
            AboutRow(AboutLink("项目主页", UpdateChecker.Repository),
                AboutLink("版本记录", UpdateChecker.Releases),
                AboutLink("问题反馈", UpdateChecker.Repository + "/issues"));

            Divider();
            Subtitle("支持开发");
            BodyText("如果 AxisTune 帮到了你，欢迎支持后续开发与维护。", 12, "Subtle", 13);
            AboutRow(AboutLink("爱发电", "https://afdian.com/a/nicedayzhu", "Afdian.png"),
                AboutLink("Ko-fi", "https://ko-fi.com/K6C623WHCQ", "KoFi.png"));
            var note = Paragraph("赞助完全自愿，所有功能均可免费使用。", 0, "Muted", 12);
            note.Margin = new Thickness(0, 9, 0, 0);
            Body.Children.Add(note);
            Actions(ActionButton("返回设置", () => Settings(null, null)));
        }

        void ShowLicenses()
        {
            var notices = new[]
            {
                (Name: "AxisTune", File: "AxisTune.txt", Title: Program.ProductName, Url: UpdateChecker.Repository),
                (Name: "Raw Accel", File: "RawAccel.txt", Title: "Raw Accel 1.7.1", Url: Assets.Site),
                (Name: "Newtonsoft.Json", File: "Newtonsoft.Json.txt", Title: "Newtonsoft.Json 13.0.1", Url: "https://github.com/JamesNK/Newtonsoft.Json")
            };
            Panel("许可与来源");
            var content = new TextBox
            {
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, Height = 282,
                Padding = new Thickness(0, 0, 5, 0), IsUndoEnabled = false
            };
            content.SetResourceReference(ForegroundProperty, "Subtle");
            content.SetResourceReference(TextBox.SelectionBrushProperty, "Blue");
            var box = new Border
            {
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(13, 11, 5, 11), Child = content
            };
            box.SetResourceReference(Border.BackgroundProperty, "GridBg");
            box.SetResourceReference(Border.BorderBrushProperty, "Line");
            var tabs = new Button[notices.Length];
            int current = 0;
            var info = Paragraph("", 0, "Text", 14);
            info.FontWeight = FontWeights.SemiBold;
            info.Margin = new Thickness(0, 18, 0, 0);
            var source = ActionButton("项目来源", () => Launch(notices[current].Url), "TextAction");
            void Choose(int index)
            {
                current = index;
                var item = notices[index];
                for (int j = 0; j < tabs.Length; j++)
                    tabs[j].Style = (Style)FindResource(j == index ? "Primary" : "Btn");
                info.Text = item.Title;
                source.ToolTip = item.Url;
                AutomationProperties.SetName(content, item.Name + " 许可原文");
                try
                {
                    // Keep original files embedded byte-for-byte, reflow hard-wrapped lines for reading.
                    var text = Encoding.UTF8.GetString(Components.Read(item.File)).TrimStart('\uFEFF').TrimEnd();
                    var blocks = text.Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.None);
                    content.Text = string.Join("\n\n", blocks.Select(p => p.Replace('\n', ' ')));
                    content.ScrollToHome();
                }
                catch (System.IO.InvalidDataException ex) { content.Text = ex.Message; }
            }
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                tabs[i] = ActionButton(notices[index].Name, () => Choose(index));
                tabs[i].Padding = new Thickness(5, 0, 5, 0);
            }
            AboutRow(tabs);
            Body.Children.Add(info);
            Body.Children.Add(box);
            Actions(source, ActionButton("返回设置", () => Settings(null, null)));
            Choose(0);
        }
    }
}
