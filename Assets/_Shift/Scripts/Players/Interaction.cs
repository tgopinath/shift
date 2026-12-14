namespace Shift.Players
{
    public enum InteractionKind
    {
        Tap,
        Hold,
    }

    /// <summary>Something the player can use with the Interact button (doors, objective stations).</summary>
    public interface IInteractable
    {
        string Prompt { get; }
        InteractionKind Kind { get; }
        float HoldSeconds { get; }
        bool CanInteract(PlayerRoot player, out string reason);
        void Interact(PlayerRoot player);
        UnityEngine.Transform transform { get; }
    }
}
