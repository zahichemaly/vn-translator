using System.Text;
using Vnt.Core;

namespace Vnt.KiriKiri.Psb;

/// <summary>
/// The PSB name table: object key names stored as a byte trie in three unsigned arrays
/// (offsets, tree, tails). Each name is found by walking from its tail node up to the root.
/// </summary>
internal static class PsbNameTree
{
    public static List<string> Decode(IReadOnlyList<ulong> offsets, IReadOnlyList<ulong> tree, IReadOnlyList<ulong> tails)
    {
        var names = new List<string>(tails.Count);
        var bytes = new List<byte>();
        foreach (ulong tail in tails)
        {
            bytes.Clear();
            ulong id = At(tree, tail);
            int guard = 0;
            while (id != 0)
            {
                ulong parent = At(tree, id);
                bytes.Add((byte)(id - At(offsets, parent)));
                id = parent;
                if (++guard > 4096)
                {
                    throw new VntException("The PSB name table is damaged (a name loops).");
                }
            }

            bytes.Reverse();
            names.Add(Encoding.UTF8.GetString(bytes.ToArray()));
        }

        return names;
    }

    /// <summary>
    /// Builds the three arrays for a list of names. Children are laid out in ascending byte order, so the result
    /// is the same every time.
    /// </summary>
    public static (List<ulong> Offsets, List<ulong> Tree, List<ulong> Tails) Encode(IReadOnlyList<string> names)
    {
        var root = new Node();
        for (int i = 0; i < names.Count; i++)
        {
            Node node = root;
            foreach (byte b in Encoding.UTF8.GetBytes(names[i]))
            {
                node = node.Child(b);
            }

            node.Child(0).NameIndex = i;
        }

        var offsets = new SparseList { 1 };
        var tree = new SparseList();
        var tails = new SparseList();
        Build(root, offsets, tree, tails);
        return (offsets.Values, tree.Values, tails.Values);
    }

    private static void Build(Node node, SparseList offsets, SparseList tree, SparseList tails)
    {
        byte minValue = node.Children.Count > 0 ? node.Children.Keys.First() : (byte)0;

        foreach ((byte value, Node child) in node.Children)
        {
            ulong id = node.Id == 0 || minValue < 1
                ? value + offsets.Get(node.Id)
                : (ulong)(value - minValue) + node.BeginPosition;
            tree.Set(id, node.Id);
            child.Id = id;
        }

        foreach ((byte value, Node child) in node.Children)
        {
            ulong childMax = child.Children.Count > 0 ? child.Children.Keys.Last() : 0UL;
            ulong childMin = child.Children.Count > 0 ? child.Children.Keys.First() : 0UL;

            ulong position;
            if ((ulong)tree.Count > childMax)
            {
                position = (ulong)tree.Count;
            }
            else
            {
                tree.Set(childMax, 0);
                position = (ulong)tree.Count;
            }

            tree.Set(position + (childMax - childMin), 0);

            if (value == 0)
            {
                offsets.Set(child.Id, (ulong)child.NameIndex);
                tails.Set((ulong)child.NameIndex, child.Id);
            }
            else
            {
                offsets.Set(child.Id, position - childMin);
                child.BeginPosition = position;
            }
        }

        foreach (Node child in node.Children.Values)
        {
            Build(child, offsets, tree, tails);
        }
    }

    private static ulong At(IReadOnlyList<ulong> list, ulong index) =>
        index < (ulong)list.Count ? list[(int)index] : throw new VntException("The PSB name table is damaged.");

    private sealed class Node
    {
        public SortedDictionary<byte, Node> Children { get; } = new();

        public ulong Id { get; set; }

        public ulong BeginPosition { get; set; }

        public int NameIndex { get; set; } = -1;

        public Node Child(byte value)
        {
            if (!Children.TryGetValue(value, out Node? child))
            {
                child = new Node();
                Children[value] = child;
            }

            return child;
        }
    }

    private sealed class SparseList : List<ulong>
    {
        public List<ulong> Values => this;

        public ulong Get(ulong index) => index < (ulong)Count ? this[(int)index] : 0;

        public void Set(ulong index, ulong value)
        {
            while ((ulong)Count <= index)
            {
                Add(0);
            }

            this[(int)index] = value;
        }
    }
}
