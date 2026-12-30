using ICSharpCode.AvalonEdit.Document;

namespace SqlWorkbench.Editor;

internal sealed class VimJumpList
{
    private const int Capacity = 100;
    private readonly List<TextAnchor> entries = [];
    private int index;

    public void RecordJump(TextDocument document, int origin)
    {
        int line = document.GetLineByOffset(origin).LineNumber;
        entries.RemoveAll(anchor => document.GetLineByOffset(anchor.Offset).LineNumber == line);
        Append(document, origin);
        index = entries.Count;
    }

    public int? Navigate(TextDocument document, int currentOffset, int distance)
    {
        if (distance < 0 && index == entries.Count && entries.Count > 0)
        {
            if (entries[^1].Offset != currentOffset)
            {
                Append(document, currentOffset);
            }
            index = entries.Count - 1;
        }
        int target = index + distance;
        if (target < 0 || target >= entries.Count)
        {
            return null;
        }

        index = target;
        return entries[index].Offset;
    }

    private void Append(TextDocument document, int offset)
    {
        var anchor = document.CreateAnchor(offset);
        anchor.SurviveDeletion = true;
        entries.Add(anchor);
        if (entries.Count > Capacity)
        {
            entries.RemoveAt(0);
        }
    }
}