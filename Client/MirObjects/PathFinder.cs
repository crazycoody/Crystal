using Client.MirScenes;

namespace Client.MirObjects
{
    public class Heap<T> where T : IHeapItem<T>
    {
        private T[] items;
        private int currentItemCount;

        public Heap(int maxHeapSize)
        {
            items = new T[maxHeapSize];
        }

        public void Add(T item)
        {
            if (currentItemCount == items.Length)
                Array.Resize(ref items, Math.Max(1, currentItemCount * 2));
            item.HeapIndex = currentItemCount;
            items[currentItemCount] = item;
            SortUp(item);
            currentItemCount++;
        }

        public T RemoveFirst()
        {
            T firstItem = items[0];
            currentItemCount--;

            items[0] = items[currentItemCount];
            items[0].HeapIndex = 0;

            SortDown(items[0]);

            return firstItem;
        }

        public void UpdateItem(T item)
        {
            SortUp(item);
        }

        public int Count { get { return currentItemCount; } }

        public bool Contains(T item)
        {
            // A node can still hold an index from an earlier, larger search.
            return (uint)item.HeapIndex < currentItemCount && Equals(items[item.HeapIndex], item);
        }

        private void SortDown(T item)
        {
            while (true)
            {
                int childIndexLeft = (item.HeapIndex * 2) + 1;
                int childIndexRight = (item.HeapIndex * 2) + 2;
                int swapIndex = 0;

                if (childIndexLeft < currentItemCount)
                {
                    swapIndex = childIndexLeft;
                    if (childIndexRight < currentItemCount)
                    {
                        if (items[childIndexLeft].CompareTo(items[childIndexRight]) < 0)
                        {
                            swapIndex = childIndexRight;
                        }
                    }

                    if (item.CompareTo(items[swapIndex]) < 0)
                    {
                        Swap(item, items[swapIndex]);
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    return;
                }
            }
        }

        private void SortUp(T item)
        {
            int parentIndex = (item.HeapIndex - 1) / 2;

            while (true)
            {
                T parentItem = items[parentIndex];
                if (item.CompareTo(parentItem) > 0)
                {
                    Swap(item, parentItem);
                }
                else
                    break;

                parentIndex = (item.HeapIndex - 1) / 2;
            }
        }

        private void Swap(T itemA, T itemB)
        {
            items[itemA.HeapIndex] = itemB;
            items[itemB.HeapIndex] = itemA;

            int itemAIndex = itemA.HeapIndex;
            itemA.HeapIndex = itemB.HeapIndex;
            itemB.HeapIndex = itemAIndex;
        }
    }

    public interface IHeapItem<T> : IComparable<T>
    {
        int HeapIndex
        {
            get; set;
        }
    }

    public class Node : IHeapItem<Node>
    {
        public bool Walkable
        {
            get { return Map.EmptyCell(Location); }
        }

        public MapControl Map;
        public Point Location;
        public Node Parent;

        public int GCost, HCost;

        public int FCost
        {
            get { return GCost + HCost; }
        }

        private int _heapIndex;

        public int HeapIndex
        {
            get { return _heapIndex; }
            set { _heapIndex = value; }
        }

        public int CompareTo(Node nodeToCompare)
        {
            int compare = FCost.CompareTo(nodeToCompare.FCost);
            if (compare == 0)
            {
                compare = HCost.CompareTo(nodeToCompare.HCost);
            }
            return -compare;
        }

        public Node(MapControl map, int x, int y)
        {
            Map = map;
            Location = new Point(x, y);
        }
    }

    public class PathFinder
    {
        private Node[,] Grid;

        public MapControl Map;

        public int MaxSize
        {
            get { return Map.Width * Map.Height; }
        }

        public PathFinder(MapControl map)
        {
            Map = map;

            Grid = new Node[Map.Width, Map.Height];
        }

        public List<Node> FindPath(Point start, Point target, int MaxNodes = 0)
        {
            if (!Map.InBounds(start) || !Map.InBounds(target) || (start != target && !Map.EmptyCell(target)))
                return null;
            Node startNode = GetNode(start);
            Node targetNode = GetNode(target);
            startNode.GCost = 0;
            startNode.HCost = GetDistance(startNode, targetNode);
            startNode.Parent = null;

            // Only expand visited cells. Take a fresh occupancy snapshot each
            // search rather than enumerating every actor for every neighbour.
            var occupied = MapControl.Objects.Values.Where(o => o.Blocking).Select(o => o.CurrentLocation).ToHashSet();
            Heap<Node> openSet = new Heap<Node>(64);
            HashSet<Node> closedSet = new HashSet<Node>();

            openSet.Add(startNode);

            while (openSet.Count > 0)
            {
                Node currentNode = openSet.RemoveFirst();

                closedSet.Add(currentNode);

                if (currentNode == targetNode)
                {
                    var path = RetracePath(startNode, targetNode);
                    return MaxNodes == 0 || path.Count < MaxNodes ? path : null;
                }

                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0) continue;
                    Point at = new(currentNode.Location.X + x, currentNode.Location.Y + y);
                    if (!Map.TerrainOpen(at) || occupied.Contains(at)) continue;

                    Node neighbor = GetNode(at);
                    if (closedSet.Contains(neighbor)) continue;
                    int cost = currentNode.GCost + (x == 0 || y == 0 ? 10 : 14);
                    bool queued = openSet.Contains(neighbor);
                    if (queued && cost >= neighbor.GCost) continue;
                    neighbor.GCost = cost;
                    neighbor.HCost = GetDistance(neighbor, targetNode);
                    neighbor.Parent = currentNode;
                    if (queued) openSet.UpdateItem(neighbor);
                    else openSet.Add(neighbor);
                }
            }

            return null;
        }

        public List<Node> RetracePath(Node startNode, Node endNode)
        {
            List<Node> path = new List<Node>();
            Node currentNode = endNode;

            while (currentNode != startNode)
            {
                path.Add(currentNode);
                currentNode = currentNode.Parent;
            }

            path.Add(startNode);
            path.Reverse();

            return path;
        }

        private int GetDistance(Node nodeA, Node nodeB)
        {
            int distX = Math.Abs(nodeA.Location.X - nodeB.Location.X);
            int distY = Math.Abs(nodeA.Location.Y - nodeB.Location.Y);

            if (distX > distY)
                return 14 * distY + (10 * (distX - distY));

            return 14 * distX + (10 * (distY - distX));
        }

        private Node GetNode(Point location)
        {
            return Grid[location.X, location.Y] ??= new Node(Map, location.X, location.Y);
        }

        // Reuse the planned route until something blocks it or the server
        // corrects our position. Never run past a bend or skip the destination.
        internal List<Node> Remaining(List<Node> route, Point here)
        {
            if (route == null || route.Count == 0 || route[^1].Location == here) return null;
            var end = route[^1].Location;
            int from = route.FindIndex(n => n.Location == here);
            if (from >= 0) route.RemoveRange(0, from + 1);
            if (route.Count > 0 && Functions.InRange(here, route[0].Location, 1) && route[0].Walkable)
                return route;
            var replacement = FindPath(here, end);
            if (replacement == null || replacement.Count < 2) return null;
            replacement.RemoveAt(0);
            return replacement;
        }

        internal static bool Straight(List<Node> path, Point start, MirDirection direction, int stride)
        {
            if (path.Count < stride) return false;
            for (int i = 0; i < stride; i++)
                if (path[i].Location != Functions.PointMove(start, direction, i+1)) return false;
            return true;
        }
    }
}
