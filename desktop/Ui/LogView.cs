using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace DonDia;

/// <summary>
/// The shared read-only log. CLI section headers ("➤ Developer tools") print in bold;
/// Text keeps the plain output for the outcome parsers and Copy, as a TextBox would.
/// </summary>
public sealed class LogView : RichTextBox
{
    public const char SectionMarker = '➤';

    private readonly StringBuilder text = new();
    private Paragraph? line;

    public LogView()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        Document = new FlowDocument { PagePadding = new Thickness(0) };
        Clear();
    }

    public string Text
    {
        get => text.ToString();
        set
        {
            Clear();
            AppendText(value);
        }
    }

    public new void AppendText(string value)
    {
        text.Append(value);
        var parts = value.Split('\n');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) StartLine();
            var part = parts[i].TrimEnd('\r');
            if (part.Length == 0) continue;
            var run = new Run(part);
            if (line!.Inlines.Count == 0 && IsSectionHeader(part)) run.FontWeight = FontWeights.Bold;
            line.Inlines.Add(run);
        }
    }

    public void Clear()
    {
        text.Clear();
        Document.Blocks.Clear();
        StartLine();
    }

    internal static bool IsSectionHeader(string line) => line.TrimStart().StartsWith(SectionMarker);

    private void StartLine()
    {
        line = new Paragraph { Margin = new Thickness(0) };
        Document.Blocks.Add(line);
    }
}
