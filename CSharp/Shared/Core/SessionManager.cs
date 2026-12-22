using System;
using System.Collections.Generic;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Core
{
    /// <summary>
    /// Gerencia sessões de reparo ativas e persistência da seleção de minigame após cancelamento.
    /// </summary>
    public sealed class SessionManager
    {
        private readonly object _syncLock = new object();
        private readonly Dictionary<Guid, RepairSession> _bySessionId = new Dictionary<Guid, RepairSession>();
        private readonly Dictionary<ushort, Guid> _byItemId = new Dictionary<ushort, Guid>();
        private readonly Dictionary<ushort, Guid> _byCharacterId = new Dictionary<ushort, Guid>();
        private readonly Dictionary<(ushort CharacterId, ushort ItemId), MinigameId> _persistedSelections =
            new Dictionary<(ushort CharacterId, ushort ItemId), MinigameId>();
        private readonly Dictionary<(ushort CharacterId, ushort ItemId), MinigameId> _lastFailedMinigames =
            new Dictionary<(ushort CharacterId, ushort ItemId), MinigameId>();
        private readonly List<(ushort CharacterId, ushort ItemId)> _keysScratch =
            new List<(ushort CharacterId, ushort ItemId)>();
        private volatile int _activeCount;

        public int ActiveCount => _activeCount;

        public bool IsItemLocked(ushort itemEntityId)
        {
            if (_activeCount == 0) return false;
            lock (_syncLock)
            {
                return _byItemId.ContainsKey(itemEntityId);
            }
        }

        public bool IsCharacterRepairing(ushort characterEntityId)
        {
            if (_activeCount == 0) return false;
            lock (_syncLock)
            {
                return _byCharacterId.ContainsKey(characterEntityId);
            }
        }

        public bool TryGetById(Guid sessionId, out RepairSession session)
        {
            lock (_syncLock)
            {
                return _bySessionId.TryGetValue(sessionId, out session!);
            }
        }

        public bool TryGetByItem(ushort itemEntityId, out RepairSession session)
        {
            lock (_syncLock)
            {
                session = null!;
                return _byItemId.TryGetValue(itemEntityId, out Guid sid) && _bySessionId.TryGetValue(sid, out session!);
            }
        }

        public bool TryGetByCharacter(ushort characterEntityId, out RepairSession session)
        {
            lock (_syncLock)
            {
                session = null!;
                return _byCharacterId.TryGetValue(characterEntityId, out Guid sid) && _bySessionId.TryGetValue(sid, out session!);
            }
        }

        public bool TryGetPersistedSelection(ushort characterEntityId, ushort itemEntityId, out MinigameId minigameId)
        {
            lock (_syncLock)
            {
                return _persistedSelections.TryGetValue((characterEntityId, itemEntityId), out minigameId);
            }
        }

        public void PersistSelection(ushort characterEntityId, ushort itemEntityId, MinigameId minigameId)
        {
            lock (_syncLock)
            {
                _persistedSelections[(characterEntityId, itemEntityId)] = minigameId;
            }
        }

        public void ClearPersistedForItem(ushort itemEntityId)
        {
            lock (_syncLock)
            {
                RemoveKeysForItemLocked(_persistedSelections, itemEntityId);
            }
        }

        public bool TryGetLastFailedMinigame(ushort characterEntityId, ushort itemEntityId, out MinigameId minigameId)
        {
            lock (_syncLock)
            {
                return _lastFailedMinigames.TryGetValue((characterEntityId, itemEntityId), out minigameId);
            }
        }

        public void RecordFailedMinigame(ushort characterEntityId, ushort itemEntityId, MinigameId minigameId)
        {
            lock (_syncLock)
            {
                _lastFailedMinigames[(characterEntityId, itemEntityId)] = minigameId;
            }
        }

        public void ClearLastFailedForItem(ushort itemEntityId)
        {
            lock (_syncLock)
            {
                RemoveKeysForItemLocked(_lastFailedMinigames, itemEntityId);
            }
        }

        private void RemoveKeysForItemLocked(Dictionary<(ushort CharacterId, ushort ItemId), MinigameId> map, ushort itemEntityId)
        {
            _keysScratch.Clear();
            foreach (var key in map.Keys)
            {
                if (key.ItemId == itemEntityId)
                {
                    _keysScratch.Add(key);
                }
            }

            for (int i = 0; i < _keysScratch.Count; i++)
            {
                map.Remove(_keysScratch[i]);
            }
        }

        public bool TryRegister(RepairSession session)
        {
            if (session == null) return false;

            lock (_syncLock)
            {
                if (_bySessionId.ContainsKey(session.SessionId) ||
                    _byItemId.ContainsKey(session.ItemEntityId) ||
                    _byCharacterId.ContainsKey(session.CharacterEntityId))
                {
                    return false;
                }

                _bySessionId[session.SessionId] = session;
                _byItemId[session.ItemEntityId] = session.SessionId;
                _byCharacterId[session.CharacterEntityId] = session.SessionId;
                _activeCount = _bySessionId.Count;
                return true;
            }
        }

        public bool Remove(Guid sessionId, out RepairSession? removed)
        {
            lock (_syncLock)
            {
                if (!_bySessionId.TryGetValue(sessionId, out removed)) return false;

                _bySessionId.Remove(sessionId);

                if (_byItemId.TryGetValue(removed.ItemEntityId, out Guid itemSessionId) && itemSessionId == sessionId)
                {
                    _byItemId.Remove(removed.ItemEntityId);
                }

                if (_byCharacterId.TryGetValue(removed.CharacterEntityId, out Guid charSessionId) && charSessionId == sessionId)
                {
                    _byCharacterId.Remove(removed.CharacterEntityId);
                }

                _activeCount = _bySessionId.Count;
                return true;
            }
        }

        public void CopyActiveSessionsTo(List<RepairSession> destination)
        {
            if (destination == null) return;

            lock (_syncLock)
            {
                destination.Clear();
                foreach (RepairSession session in _bySessionId.Values)
                {
                    destination.Add(session);
                }
            }
        }

        public void Clear()
        {
            lock (_syncLock)
            {
                _bySessionId.Clear();
                _byItemId.Clear();
                _byCharacterId.Clear();
                _persistedSelections.Clear();
                _lastFailedMinigames.Clear();
                _keysScratch.Clear();
                _activeCount = 0;
            }
        }
    }
}
