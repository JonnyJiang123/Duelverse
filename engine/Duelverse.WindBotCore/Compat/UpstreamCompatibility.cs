namespace YGOSharp.OCGWrapper
{
    // The worker supplies live attack/defence through ClientCard itself. Upstream
    // WindBot only needs this lightweight type for optional card-database lookups.
    public sealed class NamedCard
    {
        public string Name { get; } = "";
        public int Alias { get; } = 0;
        public int Attack { get; } = 0;
        public long Setcode { get; } = 0;
        public static NamedCard Get(int _) => null;
    }
}

namespace WindBot.Game
{
    public sealed class Dialogs
    {
        public Dialogs(string _, System.Action<string, bool> __, string ___) { }
        public void SendSorry() { }
        public void SendDeckSorry(string _) { }
        public void SendWelcome() { }
        public void SendDuelStart() { }
        public void SendNewTurn() { }
        public void SendOnDirectAttack() { }
        public void SendOnDirectAttack(string _) { }
        public void SendActivate(string _) { }
        public void SendAttack(string _, string __) { }
        public void SendSetMonster() { }
        public void SendSummon(string _) { }
        public void SendChaining(string _) { }
        public void SendEndTurn() { }
        public void SendDirectAttack(string _) { }
    }
}
