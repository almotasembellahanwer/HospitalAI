using System.Globalization;

namespace HospitalAI.Modules.Copilot.Application;

public readonly record struct PassageSpan(int Start, int Length);

public static class PassageSplitter
{
    public const int MaxLength = 1000;
    public const int Overlap = 150;
    private const int MinLengthAtBreak = MaxLength / 2;
    private const string SentenceEnds = ".!?؟۔。";

    public static IReadOnlyList<PassageSpan> Split(string text)
    {
        var boundaries = StringInfo.ParseCombiningCharacters(text);
        var passages = new List<PassageSpan>();
        var start = 0;
        while (start < text.Length)
        {
            var end = text.Length - start <= MaxLength ? text.Length : EndOfPassage(text, boundaries, start);
            if (!text.AsSpan(start, end - start).IsWhiteSpace())
            {
                passages.Add(new PassageSpan(start, end - start));
            }

            start = end == text.Length ? end : StartOfNext(boundaries, start, end);
        }

        return passages;
    }

    private static int EndOfPassage(string text, int[] boundaries, int start)
    {
        var limit = start + MaxLength;
        var earliest = start + MinLengthAtBreak;
        var sentenceEnd = 0;
        for (var end = limit; end >= earliest; end--)
        {
            if (Array.BinarySearch(boundaries, end) < 0)
            {
                continue;
            }

            if (text[end - 1] == '\n')
            {
                return end;
            }

            if (sentenceEnd == 0 && char.IsWhiteSpace(text[end - 1]) && SentenceEnds.Contains(text[end - 2], StringComparison.Ordinal))
            {
                sentenceEnd = end;
            }
        }

        return sentenceEnd > 0 ? sentenceEnd : LastBoundary(text, boundaries, start, limit);
    }

    private static int LastBoundary(string text, int[] boundaries, int start, int limit)
    {
        var index = Array.BinarySearch(boundaries, limit);
        var boundary = boundaries[index >= 0 ? index : ~index - 1];
        if (boundary > start)
        {
            return boundary;
        }

        return char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
    }

    private static int StartOfNext(int[] boundaries, int start, int end)
    {
        var index = Array.BinarySearch(boundaries, end - Overlap);
        index = index >= 0 ? index : ~index;
        var next = index < boundaries.Length ? boundaries[index] : end;
        return next > start && next < end ? next : end;
    }
}
