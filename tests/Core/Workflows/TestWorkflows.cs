using System.Text;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Files;

namespace Wreq.Core.Tests.Workflows;

internal static class TestWorkflows
{
    public const string Small = """
        schemaVersion: 3
        name: small
        roles: { author: { can: [create, edit, link, review-links, remove] } }
        flow:
          draft: { in-review: [author], approved: [author], obsolete: [author] }
          in-review: { draft: [author] }
          approved: { draft: [author], obsolete: [author] }
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
          designDocument:
            kind: document
            prefix: DD
            fields:
              title: { type: string, required: true }
              text: { type: markdown }
              size: { type: integer, max: 9 }
              kind: { type: enum, values: [a, b] }
        linkTypes:
          follows: { from: designDocument, to: designDocument, suspectOnChange: true }
        """;

    public static WorkflowReader Reader { get; } = new(new YamlReader());

    public static ReadOnlyMemory<byte> File(string text) => Encoding.UTF8.GetBytes(text);
}
