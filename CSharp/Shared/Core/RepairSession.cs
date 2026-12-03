using System;
using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Core
{
    public enum RepairSessionOutcome : byte
    {
        Cancelled = 0,
        Success = 1,
        Failed = 2
    }

    public sealed class RepairSession
    {
        public Guid SessionId { get; }
        public ushort ItemEntityId { get; }
        public ushort CharacterEntityId { get; }
        public EquipmentCategory Category { get; }
        public MinigameId MinigameId { get; }
        public int RandomSeed { get; }
        public float EffectiveSkillFactor { get; }
        public float InitialCondition { get; }
        public DateTime CreatedAtUtc { get; }

        public RepairSession(
            Guid sessionId,
            ushort itemEntityId,
            ushort characterEntityId,
            EquipmentCategory category,
            MinigameId minigameId,
            int randomSeed,
            float effectiveSkillFactor,
            float initialCondition,
            DateTime createdAtUtc)
        {
            SessionId = sessionId;
            ItemEntityId = itemEntityId;
            CharacterEntityId = characterEntityId;
            Category = category;
            MinigameId = minigameId;
            RandomSeed = randomSeed;
            EffectiveSkillFactor = effectiveSkillFactor;
            InitialCondition = initialCondition;
            CreatedAtUtc = createdAtUtc;
        }

        public Item? Item => Entity.FindEntityByID(ItemEntityId) as Item;
        public Character? Character => Entity.FindEntityByID(CharacterEntityId) as Character;
        public Repairable? Repairable => Item?.GetComponent<Repairable>();
    }
}