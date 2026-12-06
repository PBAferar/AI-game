using UnityEngine;

namespace ParcelEscape
{
    public enum ParcelObstacleKind { Wall, LowBarrier, WindowWall, Overhead }

    /// <summary>
    /// Marks solid obstacle geometry: a head-on hit knocks the parcel back (bonk).
    /// Height grammar: Wall (2.8 m) can't be jumped -> change lane; LowBarrier (~0.7 m) -> jump;
    /// WindowWall -> change lane to the window and jump through the glass; Overhead (beam, bottom ~0.75 m) -> swipe down and slide under.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelObstacle : MonoBehaviour
    {
        [SerializeField] private ParcelObstacleKind _kind = ParcelObstacleKind.Wall;
        public ParcelObstacleKind Kind => _kind;
        public void SetKind(ParcelObstacleKind kind) => _kind = kind;
    }
}
