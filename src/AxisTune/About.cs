using AxisTune.Core;
using System;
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
    }
}
