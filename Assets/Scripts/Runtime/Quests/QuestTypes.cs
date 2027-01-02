using System;
using System.Collections.Generic;

namespace BarPromenade
{
    public enum QuestId
    {
        None = 0,
        FeedTheCat = 1,

        /// <summary>
        /// The gravedigger's first job: the cemetery watchman marks
        /// out a vacant plot and the hero digs the hole.
        /// </summary>
        DigTheGrave = 2,

        // Retired IDs 3 and 4 (house and scarf) stay reserved.
        EaseHangover = 5,
        FindAmmunition = 6,
        MedicalInsurance = 7
    }

    public enum QuestStatus
    {
        NotStarted = 0,
        Active = 1,
        Completed = 2
    }

    public readonly struct QuestDefinition
    {
        internal QuestDefinition(
            QuestId id,
            string titleLocalizationKey,
            string activeDescriptionLocalizationKey,
            string completedDescriptionLocalizationKey,
            bool isRepeatable = false)
        {
            Id = id;
            IsRepeatable = isRepeatable;
            TitleLocalizationKey = titleLocalizationKey;
            ActiveDescriptionLocalizationKey =
                activeDescriptionLocalizationKey;
            CompletedDescriptionLocalizationKey =
                completedDescriptionLocalizationKey;
        }

        public QuestId Id { get; }
        public string TitleLocalizationKey { get; }
        public string ActiveDescriptionLocalizationKey { get; }
        public string CompletedDescriptionLocalizationKey { get; }

        /// <summary>
        /// True for work that is given again once it is done. Its existing entry can return to active.
        /// </summary>
        public bool IsRepeatable { get; }
    }

    public readonly struct QuestLogEntry
    {
        internal QuestLogEntry(QuestId id, QuestStatus status, int step = 0)
        {
            Id = id;
            Status = status;
            Step = step;
        }

        public QuestId Id { get; }
        public QuestStatus Status { get; }
        public int Step { get; }
    }

    public static class QuestCatalog
    {
        private static readonly QuestDefinition[] Definitions =
        {
            new QuestDefinition(
                QuestId.FeedTheCat,
                "quest.feed_cat.title",
                "quest.feed_cat.description.active",
                "quest.feed_cat.description.completed"),
            new QuestDefinition(
                QuestId.EaseHangover,
                "quest.hangover.title",
                "quest.hangover.active",
                "quest.hangover.completed",
                true),
            new QuestDefinition(
                QuestId.FindAmmunition,
                "quest.ammunition.title",
                "quest.ammunition.active",
                "quest.ammunition.completed"),
            new QuestDefinition(QuestId.MedicalInsurance, "quest.hall.title", "quest.hall.0", "quest.hall.done"),
            new QuestDefinition(
                QuestId.DigTheGrave,
                "quest.dig_grave.title",
                "quest.dig_grave.description.active",
                "quest.dig_grave.description.completed",
                true)
        };

        private static readonly IReadOnlyList<QuestDefinition>
            DefinitionsView = Array.AsReadOnly(Definitions);

        public static IReadOnlyList<QuestDefinition> All =>
            DefinitionsView;

        public static bool TryGet(
            QuestId id,
            out QuestDefinition definition)
        {
            for (int index = 0; index < Definitions.Length; index++)
            {
                if (Definitions[index].Id == id)
                {
                    definition = Definitions[index];
                    return true;
                }
            }

            definition = default;
            return false;
        }

        public static QuestDefinition Get(QuestId id)
        {
            if (TryGet(id, out QuestDefinition definition))
            {
                return definition;
            }

            throw new ArgumentOutOfRangeException(
                nameof(id),
                id,
                "The quest is not present in the quest catalog.");
        }
    }
}
