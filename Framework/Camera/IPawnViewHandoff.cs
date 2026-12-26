using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>
    /// Exposes camera look orientation on a pawn so systems such as character swapping
    /// can preserve aim/view continuity across pawn transitions without coupling to concrete pawn types.
    /// </summary>
    public interface IPawnViewHandoff
    {
        Quaternion GetViewRotation();
        void SetViewRotation(Quaternion worldRotation);
    }
}
