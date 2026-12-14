namespace Shift.Maps
{
    /// <summary>
    /// Who decides map state. Offline it's null and objects change themselves. Online the network
    /// layer sets it: requests go to the host, which writes the networked masks every peer applies.
    /// </summary>
    public interface IMapAuthority
    {
        void RequestDoor(int doorIndex, bool open);
        void RequestShrine(int shrineIndex, Shift.Players.PlayerRoot by);
    }

    public static class MapNet
    {
        public static IMapAuthority Authority { get; set; }
    }
}
