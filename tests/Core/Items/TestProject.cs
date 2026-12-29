using NSubstitute;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Items;

/// <summary>Project WREQ pinned to workflow 'items' version 1, set up on mocked data providers.</summary>
internal static class TestProject
{
    public const string Key = "WREQ";

    public const string Yaml = """
        schemaVersion: 2
        name: items
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title:    { type: string, required: true }
              kind:     { type: enum, values: [functional, constraint], required: true }
              estimate: { type: integer, min: 0, max: 100 }
              text:     { type: markdown, required: true }
            statuses: [draft, approved]
            initialStatus: draft
          acceptanceCriterion:
            prefix: AC
            fields:
              title: { type: string, required: true }
              kind:  { type: string }
              then:  { type: markdown }
            statuses: [proposed, accepted]
            initialStatus: proposed
          testPlan:
            kind: document
            prefix: TP
            fields:
              title: { type: string, required: true }
              text:  { type: markdown, required: true }
            statuses: [draft]
            initialStatus: draft
          behavioralTest:
            prefix: BT
            fields:
              title: { type: string, required: true }
            statuses: [draft]
            initialStatus: draft
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true }
          plannedIn: { from: acceptanceCriterion, to: testPlan }
          tests: { from: behavioralTest, to: acceptanceCriterion, required: true }
        """;

    public static WorkflowDefinition Workflow => WorkflowParser.Parse(Yaml).Value!;

    public static ItemTypeDefinition Type(string name) => Workflow.FindItemType(name)!;

    public static void Setup(IProjectRepository projects, IWorkflowRepository workflows)
    {
        projects.GetAsync(Key, Arg.Any<CancellationToken>())
            .Returns(new StoredProject(Key, "wreq", "items", 1, FixedClock.Default.UtcDateTime));
        workflows.GetAsync("items", 1, Arg.Any<CancellationToken>())
            .Returns(new StoredWorkflow("items", 1, Yaml, WorkflowHash.Compute(Yaml), FixedClock.Default.UtcDateTime));
    }
}
