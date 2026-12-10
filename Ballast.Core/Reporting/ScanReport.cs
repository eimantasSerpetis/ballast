using System.Text.Json;
using Ballast.Core.Scanning;

namespace Ballast.Core.Reporting;

/// <summary>One tree node in a serialized <see cref="ScanReport"/> (breadth-first order).</summary>
/// <param name="ParentIndex">Index of the parent in <see cref="ScanReport.Nodes"/>, or -1 for the root.</param>
public sealed record ReportNode(
    string Name,
    string FullPath,
    bool IsDirectory,
    bool IsReparsePoint,
    long FileSize,
    long TotalSize,
    bool IsComplete,
    bool HasErrors,
    DateTimeOffset ModifiedUtc,
    int ParentIndex);

/// <summary>
/// Schema-versioned JSON serialization of a scan's size tree. Saves/loads through a
/// <see cref="Stream"/> so Core needs no filesystem access; callers own the file.
/// </summary>
public sealed record ScanReport
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public string RootPath { get; init; } = "";
    public DateTimeOffset GeneratedUtc { get; init; }
    public bool Cancelled { get; init; }
    public ScanStatistics Statistics { get; init; } = new(0, 0, 0, 0);
    public IReadOnlyList<ReportNode> Nodes { get; init; } = [];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static ScanReport FromResult(ScanResult result, string rootPath, DateTimeOffset generatedUtc)
    {
        var nodes = new List<ReportNode>();
        var queue = new Queue<(SizeNode Node, int ParentIndex)>();
        queue.Enqueue((result.Root, -1));
        while (queue.Count > 0)
        {
            var (node, parentIndex) = queue.Dequeue();
            var index = nodes.Count;
            nodes.Add(new ReportNode(
                Name: node.Name,
                FullPath: node.FullPath,
                IsDirectory: node.IsDirectory,
                IsReparsePoint: node.IsReparsePoint,
                FileSize: node.FileSize,
                TotalSize: node.TotalSize,
                IsComplete: node.IsComplete,
                HasErrors: node.HasErrors,
                ModifiedUtc: node.ModifiedUtc,
                ParentIndex: parentIndex));
            foreach (var child in node.Children)
            {
                queue.Enqueue((child, index));
            }
        }

        return new ScanReport
        {
            SchemaVersion = CurrentSchemaVersion,
            RootPath = rootPath,
            GeneratedUtc = generatedUtc,
            Cancelled = result.Cancelled,
            Statistics = result.Statistics,
            Nodes = nodes,
        };
    }

    public void Save(Stream destination) =>
        JsonSerializer.Serialize(destination, this, JsonOptions);

    public static ScanReport Load(Stream source) =>
        JsonSerializer.Deserialize<ScanReport>(source, JsonOptions)
        ?? throw new InvalidDataException("Scan report is empty or not valid JSON.");

    /// <summary>Rebuilds the <see cref="SizeNode"/> tree from the flat node list.</summary>
    public SizeNode ToTree()
    {
        if (Nodes.Count == 0)
        {
            throw new InvalidDataException("Scan report has no nodes.");
        }

        var nodes = new SizeNode[Nodes.Count];
        for (var i = 0; i < Nodes.Count; i++)
        {
            var n = Nodes[i];
            nodes[i] = new SizeNode
            {
                Name = n.Name,
                FullPath = n.FullPath,
                IsDirectory = n.IsDirectory,
                IsReparsePoint = n.IsReparsePoint,
                FileSize = n.FileSize,
                TotalSize = n.TotalSize,
                IsComplete = n.IsComplete,
                HasErrors = n.HasErrors,
                ModifiedUtc = n.ModifiedUtc,
            };
        }

        for (var i = 0; i < Nodes.Count; i++)
        {
            var parentIndex = Nodes[i].ParentIndex;
            if (parentIndex >= 0 && parentIndex < Nodes.Count)
            {
                nodes[i].Parent = nodes[parentIndex];
                nodes[parentIndex].ChildrenList.Add(nodes[i]);
            }
        }

        return nodes[0];
    }
}
