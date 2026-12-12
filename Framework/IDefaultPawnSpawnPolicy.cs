namespace UnscriptedEngine
{
    /// <summary>Optional scene component that gates creation of a client's default pawn.</summary>
    public interface IDefaultPawnSpawnPolicy
    {
        bool CanSpawn(ulong clientId);
    }
}
