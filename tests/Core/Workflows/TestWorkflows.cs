using System.Text;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Files;

namespace Wreq.Core.Tests.Workflows;

internal static class TestWorkflows
{
    public const string Small = """
        schemaVersion: 2
        name: small
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
            statuses: [draft, approved]
            initialStatus: draft
          designDocument:
            kind: document
            prefix: DD
            fields:
              title: { type: string, required: true }
              text: { type: markdown }
            statuses: [draft]
            initialStatus: draft
        """;

    public static WorkflowReader Reader { get; } = new(new YamlReader());

    public static ReadOnlyMemory<byte> File(string text) => Encoding.UTF8.GetBytes(text);
}
