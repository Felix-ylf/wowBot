using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace cn.felix.wowBot.Client.Presentation;

// A deliberately small, text-only Markdown renderer. Never interprets HTML or XAML.
public static class AssistantMarkdown
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(AssistantMarkdown), new PropertyMetadata("", Render));
    public static string GetText(DependencyObject target) => (string)target.GetValue(TextProperty);
    public static void SetText(DependencyObject target, string value) => target.SetValue(TextProperty, value);

    private static void Render(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBlock block) return;
        block.Inlines.Clear();
        bool code = false, first = true;
        foreach (var line in (args.NewValue as string ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith("```")) { code = !code; continue; }
            if (!first) block.Inlines.Add(new LineBreak());
            first = false;
            if (code) { block.Inlines.Add(new Run(line) { FontFamily = new FontFamily("Consolas") }); continue; }
            var text = Regex.Replace(line, @"^\s*[-*] ", "• ");
            var heading = Regex.IsMatch(text, @"^#{1,6} ");
            text = Regex.Replace(text, @"^#{1,6} ", "");
            foreach (var part in Regex.Split(text, @"(\*\*[^*]+\*\*|`[^`]+`)"))
            {
                if (part.StartsWith("**") && part.EndsWith("**") && part.Length > 4)
                    block.Inlines.Add(new Bold(new Run(part[2..^2])));
                else if (part.StartsWith('`') && part.EndsWith('`') && part.Length > 2)
                    block.Inlines.Add(new Run(part[1..^1]) { FontFamily = new FontFamily("Consolas") });
                else block.Inlines.Add(new Run(part) { FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal });
            }
        }
    }
}
