using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    // Newline-delimited JSON messages for simultaneous turns, sent over VpnNetworkSession's game-message channel.
    // The host is authoritative: clients send picks, plans and redos; the host resolves and broadcasts results.

    [Serializable] public class NetTypeProbe { public string type; }

    [Serializable]
    public class StartPickMsg
    {
        public string type = "startPick";
        public int playerId;
        public HexKey hex;
    }

    [Serializable]
    public class StartRevealMsg
    {
        public string type = "startReveal";
        public List<StartPick> picks = new List<StartPick>();
        public List<int> repick = new List<int>();
        public bool final;
    }

    [Serializable]
    public class TurnPlanMsg
    {
        public string type = "turnPlan";
        public PlayerTurnPlan plan = new PlayerTurnPlan();
    }

    [Serializable]
    public class UnreadyMsg
    {
        public string type = "unready";
        public int playerId;
        public int turnNumber;
    }

    [Serializable]
    public class ReadyStateMsg
    {
        public string type = "readyState";
        public int turnNumber;
        public List<int> readyPlayerIds = new List<int>();
    }

    [Serializable]
    public class TurnEventsMsg
    {
        public string type = "turnEvents";
        public int turnNumber;
        public List<ResolutionEvent> events = new List<ResolutionEvent>();
        public bool hasConflict;
        public ConflictInfo conflict = new ConflictInfo();
        public bool complete;
        public List<UnitFinalState> finals = new List<UnitFinalState>();
        public BattleEnvironment environment = new BattleEnvironment();
    }

    [Serializable]
    public class RedoMsg
    {
        public string type = "redo";
        public int playerId;
        public int conflictId;
        public bool hold;
        public TurnOrder order = new TurnOrder();
    }

    [Serializable]
    public class RedoRejectedMsg
    {
        public string type = "redoRejected";
        public int playerId;
        public int conflictId;
        public string error = "";
    }
}
