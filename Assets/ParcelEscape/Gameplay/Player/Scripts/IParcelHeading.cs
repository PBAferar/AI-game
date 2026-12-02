using UnityEngine;

namespace ParcelEscape
{
    /// <summary>Anything the camera can follow: a transform plus a horizontal heading.</summary>
    public interface IParcelHeading
    {
        Vector3 Forward { get; }
    }
}
