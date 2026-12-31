using Wreq.Core.Files;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Wreq.Infrastructure.Files;

/// <summary>
/// Reads YAML that can come from anybody. So it has limits for what makes a small file expensive: deep nesting, and aliases that
/// repeat a part again and again.
/// </summary>
public sealed class YamlReader : IYamlReader
{
    private const int MaxDepth = 32;
    private const int MaxRepeatedNodes = 10_000;

    public DataNode Read(string text)
    {
        try
        {
            var parser = new SafeParser(text);
            parser.Consume<StreamStart>();
            if (parser.Accept<StreamEnd>(out _))
            {
                throw new DataFormatException("The file is empty.");
            }

            parser.Consume<DocumentStart>();
            var node = new Document(parser).Read(depth: 1);
            parser.Consume<DocumentEnd>();
            return parser.Accept<DocumentStart>(out var second)
                ? throw At(second.Start, "Only one document is possible in a file.")
                : node;
        }
        catch (YamlException e)
        {
            // Something that starts on one line can turn out to be wrong only on a later one, such as an open quote.
            throw At(e.Start, e.End.Line == e.Start.Line
                ? e.Message
                : $"{e.Message} That is at line {e.End.Line}, column {e.End.Column}.");
        }
    }

    private static DataFormatException At(Mark place, string message) =>
        new($"Line {place.Line}, column {place.Column}: {message}");

    /// <summary>
    /// The scanner of YamlDotNet throws an <see cref="InvalidOperationException"/> for some files that are no YAML, for example
    /// when a list is not closed and the next line has a key. That is no bug of ours, but a problem of the file.
    /// </summary>
    private sealed class SafeParser : IParser
    {
        private readonly Scanner _scanner;
        private readonly Parser _parser;

        public SafeParser(string text)
        {
            _scanner = new Scanner(new StringReader(text));
            _parser = new Parser(_scanner);
        }

        public ParsingEvent? Current => _parser.Current;

        public bool MoveNext()
        {
            try
            {
                return _parser.MoveNext();
            }
            catch (InvalidOperationException e)
            {
                var place = _scanner.CurrentPosition;
                throw new YamlException(
                    place, place, "This does not fit here. Perhaps a [ or { before it is not closed.", e);
            }
        }
    }

    private sealed class Document(IParser parser)
    {
        private readonly Dictionary<AnchorName, (DataNode Node, int Size)> _anchors = [];
        private int _read;
        private int _repeated;

        public DataNode Read(int depth)
        {
            if (parser.TryConsume<AnchorAlias>(out var alias))
            {
                return Repeat(alias);
            }

            var start = parser.Require<NodeEvent>();
            if (depth > MaxDepth)
            {
                throw At(start.Start, $"More than {MaxDepth} levels in each other.");
            }

            var before = _read++;
            var line = (int)start.Start.Line;
            DataNode node;
            if (parser.TryConsume<Scalar>(out var scalar))
            {
                node = new DataText(line, scalar.Value, IsNothing(scalar));
            }
            else if (parser.TryConsume<SequenceStart>(out _))
            {
                node = new DataList(line, ReadList(depth));
            }
            else
            {
                parser.Consume<MappingStart>();
                node = new DataMap(line, ReadMap(depth));
            }

            if (!start.Anchor.IsEmpty)
            {
                _anchors[start.Anchor] = (node, _read - before);
            }

            return node;
        }

        private List<DataNode> ReadList(int depth)
        {
            var items = new List<DataNode>();
            while (!parser.TryConsume<SequenceEnd>(out _))
            {
                items.Add(Read(depth + 1));
            }

            return items;
        }

        private List<KeyValuePair<string, DataNode>> ReadMap(int depth)
        {
            var entries = new List<KeyValuePair<string, DataNode>>();
            var keys = new HashSet<string>();
            while (!parser.TryConsume<MappingEnd>(out _))
            {
                if (!parser.TryConsume<Scalar>(out var key))
                {
                    throw At(parser.Current!.Start, "A key has to be a single value.");
                }

                if (!keys.Add(key.Value))
                {
                    throw At(key.Start, $"The key '{key.Value}' is there twice.");
                }

                entries.Add(new(key.Value, Read(depth + 1)));
            }

            return entries;
        }

        private DataNode Repeat(AnchorAlias alias)
        {
            // A part that repeats itself is not known yet here, so it cannot go on forever.
            if (!_anchors.TryGetValue(alias.Value, out var anchor))
            {
                throw At(alias.Start, $"There is no part '&{alias.Value}' before this.");
            }

            _repeated += anchor.Size;
            _read += anchor.Size;
            return _repeated > MaxRepeatedNodes
                ? throw At(alias.Start, "Too much is repeated with aliases.")
                : anchor.Node;
        }

        private static bool IsNothing(Scalar scalar) =>
            scalar.Style == ScalarStyle.Plain && scalar.Value is ("" or "~" or "null" or "Null" or "NULL");
    }
}
