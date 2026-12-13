using DynamiteUniverse.ChartEditor.Core;
using Parent = DynamiteUniverse.Editor.EditorAuthoredScene.Parent;

namespace DynamiteUniverse.Editor;

/// <summary>AVL interval tree. One entry per parent regardless of the duration of a path.
/// Exact head order breaks ties in projected space. Only clipping uses double precision.</summary>
internal sealed class EditorAuthoredRail
{
    private sealed class Node(Parent parent)
    {
        internal Parent Item = parent;
        internal Node? Left, Right;
        internal int Height;
        internal double End;

        internal Node Refresh()
        {
            Height = Math.Max(Left?.Height ?? 0, Right?.Height ?? 0) + 1;
            End = Math.Max(Item.Points[^1].Bar,
                Math.Max(Left?.End ?? double.NegativeInfinity, Right?.End ?? double.NegativeInfinity));
            return this;
        }

        private int Balance => (Left?.Height ?? 0) - (Right?.Height ?? 0);

        private Node RotateLeft()
        {
            var root = Right!;
            Right = root.Left;
            root.Left = Refresh();
            return root.Refresh();
        }

        private Node RotateRight()
        {
            var root = Left!;
            Left = root.Right;
            root.Right = Refresh();
            return root.Refresh();
        }

        internal Node Rebalance()
        {
            if (Balance > 1)
            {
                if (Left!.Balance < 0) Left = Left.RotateLeft();
                return RotateRight();
            }
            if (Balance < -1)
            {
                if (Right!.Balance > 0) Right = Right.RotateRight();
                return RotateLeft();
            }
            return Refresh();
        }
    }

    private Node? _root;
    internal bool Canonical { get; } = true;
    internal EditorAuthoredRail(Parent[] parents)
    {
        // Non-Shell loaders can supply a different order within a chord. Preserve it in
        // the initial display and let those charts continue through the full loader.
        for (var i = 1; i < parents.Length; ++i)
            if (StageNotePatch.Compare(parents[i - 1].Note, parents[i].Note) >= 0) Canonical = false;
        _root = Build(0, parents.Length);
        Node? Build(int start, int end)
        {
            if (start == end) return null;
            var middle = (start + end) / 2;
            return new Node(parents[middle]) { Left = Build(start, middle), Right = Build(middle + 1, end) }.Refresh();
        }
    }

    internal void Change(Parent item, bool remove) => _root = Change(_root, item, remove);

    private static Node? Change(Node? node, Parent item, bool remove)
    {
        if (node is null)
            return remove ? throw new InvalidOperationException("Missing rail entry.") : new Node(item).Refresh();
        var order = StageNotePatch.Compare(item.Note, node.Item.Note);
        if (order < 0) node.Left = Change(node.Left, item, remove);
        else if (order > 0) node.Right = Change(node.Right, item, remove);
        else
        {
            if (!remove) throw new InvalidOperationException("Duplicate rail entry.");
            if (node.Left is null) return node.Right;
            if (node.Right is null) return node.Left;
            var next = node.Right;
            while (next.Left is not null) next = next.Left;
            node.Item = next.Item;
            node.Right = Change(node.Right, next.Item, true);
        }
        return node.Rebalance();
    }

    internal void Collect(double start, double end, List<Parent> output)
    {
        Visit(_root);
        void Visit(Node? node)
        {
            if (node is null || node.End < start) return;
            Visit(node.Left);
            if (node.Item.Points[0].Bar > end) return;
            if (node.Item.Points[^1].Bar >= start) output.Add(node.Item);
            Visit(node.Right);
        }
    }

    internal IEnumerable<Parent> Parents => Traverse(_root);
    private static IEnumerable<Parent> Traverse(Node? node)
    {
        var stack = new Stack<Node>();
        while (node is not null || stack.Count != 0)
        {
            while (node is not null)
            {
                stack.Push(node);
                node = node.Left;
            }
            node = stack.Pop();
            yield return node.Item;
            node = node.Right;
        }
    }
}
