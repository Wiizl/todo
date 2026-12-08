using System.ComponentModel;
using System.Text.Json.Serialization;

namespace TodoLists.Models;

public class ListEntry : INotifyPropertyChanged
{
    bool _done;
    public string Id { get; set; } = Guid.NewGuid().ToString();
    string _text = "";
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value ?? "";
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PreviewText)));
        }
    }

    public const int PreviewMaxChars = 100;
    public const int PreviewMaxLines = 3;

    /// <summary>Shortened text for the list: at most 3 lines and 150 characters, with "..." when cut.
    /// Not saved; the full text stays in <see cref="Text"/> (long-press copies that).</summary>
    [JsonIgnore]
    public string PreviewText
    {
        get
        {
            var text = (Text ?? "").Replace("\r\n", "\n");
            var preview = text;
            var lines = preview.Split('\n');
            if (lines.Length > PreviewMaxLines) preview = string.Join("\n", lines.Take(PreviewMaxLines));
            if (preview.Length > PreviewMaxChars) preview = preview[..PreviewMaxChars];
            return preview.Length < text.Length ? preview.TrimEnd() + "..." : text;
        }
    }

    public bool Done
    {
        get => _done;
        set
        {
            if (_done == value) return;
            _done = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Done)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
