namespace Water3D
{
    public sealed class CollisionPair
    {
        internal CollisionPair(Object3D first, Object3D second)
        {
            First = first;
            Second = second;
        }

        public Object3D First { get; }
        public Object3D Second { get; }
    }
}
