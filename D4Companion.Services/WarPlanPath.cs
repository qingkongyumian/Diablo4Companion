using System.Text.Json;
using System.Text.RegularExpressions;

namespace D4Companion.Services;

// S16 (3.3.0.74415). The same numeric ID has different meanings in different trees.
// Coordinates, edges and rank limits: https://d4guides.gg/assets/data/v/3.3.0.74415/game-trees.json
public sealed record PlanNode(int Id, int X, int Y, int Group, int Max, int[] Links, string Name = "", string Desc = "");

public sealed class WarPlanPath
{
    private static readonly Dictionary<string, PlanNode[]> Trees = Load();

    private static Dictionary<string, PlanNode[]> Load()
    {
        using var input = typeof(WarPlanPath).Assembly.GetManifestResourceStream("WarPlanTrees.s16.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, PlanNode[]>>(input)!;
    }

    public static PlanNode? FindNode(string tree, int id) =>
        Trees.TryGetValue(tree, out var nodes) ? nodes.FirstOrDefault(n => n.Id == id) : null;

    public static string GetNodeDisplayName(string tree, int id)
    {
        var node = FindNode(tree, id);
        return node != null && !string.IsNullOrWhiteSpace(node.Name) ? $"{node.Name} ({id})" : id.ToString();
    }

    public PlanNode[] Nodes { get; }
    public int Budget { get; }
    public Dictionary<int, int> Target { get; } = [];
    public List<int> Steps { get; } = [];
    public string? Error { get; private set; }

    public WarPlanPath(string tree, string? imported)
    {
        Nodes = Trees[tree];
        Budget = tree switch { "Warplans_General" => 12, "Warplans_Seasonal_General" => 132, _ => 7 };
        var row = imported?.Split('\n').FirstOrDefault(line => line.StartsWith(tree + " · ", StringComparison.Ordinal));
        if (row == null) return;
        foreach (var pair in row.Split(" · ").Skip(1))
        {
            var match = Regex.Match(pair, @"^(\d+) ×(\d+)$");
            if (!int.TryParse(match.Groups[1].Value, out var id) || !int.TryParse(match.Groups[2].Value, out var rank)
                || rank <= 0 || !Nodes.Any(n => n.Id == id && n.Max >= rank) || !Target.TryAdd(id, rank))
            {
                Error = "节点或等级与 S16 不符";
                return;
            }
        }
        if (Target.Values.Sum() > Budget) { Error = "目标点数超过上限"; return; }
        // Prefer opening branches before adding extra ranks. Keep reachable steps if later nodes lack a prerequisite.
        while (Steps.Count < Target.Values.Sum())
        {
            var next = Nodes.Where(n => Target.GetValueOrDefault(n.Id) > Steps.Count(id => id == n.Id)
                && CanAdd(n, Steps)).OrderBy(n => Steps.Contains(n.Id)).ThenBy(n => n.Id).FirstOrDefault();
            if (next == null)
            {
                var blocked = Target.Keys.Where(id => Target[id] > Steps.Count(s => s == id)).OrderBy(id => id).ToArray();
                Error = Steps.Count == 0
                    ? "存在互斥或缺少相连前置，请核对版本"
                    : $"部分节点缺少前置或存在互斥冲突（{string.Join("、", blocked)}），已保留可达路线";
                return;
            }
            Steps.Add(next.Id);
        }
    }

    public bool CanAdd(PlanNode node, IReadOnlyList<int> history) =>
        history.Count < Budget && node.Max > history.Count(id => id == node.Id)
        && (node.Group < 0 || !Nodes.Any(n => n.Id != node.Id && n.Group == node.Group && history.Contains(n.Id)))
        && node.Links.Any(other => history.Contains(other) || Nodes.Any(n => n.Id == other && n.Max == 0));

    public bool IsValid(IReadOnlyList<int> history)
    {
        var prefix = new List<int>();
        foreach (var id in history)
        {
            var node = Nodes.FirstOrDefault(n => n.Id == id);
            if (node == null || !CanAdd(node, prefix)) return false;
            prefix.Add(id);
        }
        return true;
    }

    // Bounded shortest-path BFS with state deduplication so cyclic trees never freeze the UI.
    public IReadOnlyList<int> RouteTo(int destination, IReadOnlyList<int> history)
    {
        var destNode = Nodes.FirstOrDefault(n => n.Id == destination && n.Max > 0);
        if (destNode == null || !IsValid(history)) return [];
        if (CanAdd(destNode, history)) return [destination];

        int remainingBudget = Budget - history.Count;
        if (remainingBudget <= 0) return [];
        int maxDepth = Math.Min(10, remainingBudget);

        var queue = new Queue<int[]>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { string.Empty };
        queue.Enqueue([]);

        int expansions = 0;
        while (queue.TryDequeue(out var path))
        {
            if (path.Length >= maxDepth || ++expansions > 4096)
                continue;

            var assigned = history.Concat(path).ToArray();
            foreach (var node in Nodes)
            {
                if (node.Max <= 0) continue;
                if (node.Id != destination && assigned.Contains(node.Id)) continue;
                if (!CanAdd(node, assigned)) continue;
                if (node.Id == destination) return [.. path, destination];

                var nextPath = new int[path.Length + 1];
                path.CopyTo(nextPath, 0);
                nextPath[^1] = node.Id;

                var sorted = (int[])nextPath.Clone();
                Array.Sort(sorted);
                if (visited.Add(string.Join(",", sorted)))
                    queue.Enqueue(nextPath);
            }
        }
        return [];
    }

    public int? Next(IReadOnlyList<int> history)
    {
        foreach (int id in Steps)
            if (history.Count(v => v == id) < Target[id] && CanAdd(Nodes.First(n => n.Id == id), history))
                return id;
        return null;
    }

    public IReadOnlyList<PlanNode> ReachableNextNodes(IReadOnlyList<int> history) =>
        Nodes.Where(n => n.Max > 0 && CanAdd(n, history))
            .OrderByDescending(n => Target.ContainsKey(n.Id))
            .ThenBy(n => n.Id)
            .ToArray();
}
