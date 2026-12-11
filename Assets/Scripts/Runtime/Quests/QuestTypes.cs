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

        /// <summary>
        /// The one thing day one has in it. A new game stands at the
        /// foot of the village lane with the house at the top of it,
        /// and this is the log saying so. It closes on stepping
        /// inside; the house itself stays what it is.
        /// </summary>
        ReachMothersHouse = 3,

        /// <summary>
        /// The one thing his mother asks him for: the folded scarf in
        /// the chest in the parents' bedroom upstairs. It closes when
        /// the scarf is actually worn, not when it is picked up — she
        /// asked for a scarf, not for an errand.
        /// </summary>
        FindTheScarf = 4,
        EaseHangover = 5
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
        internal QuestLogEntry(QuestId id, QuestStatus status)
        {
            Id = id;
            Status = status;
        }

        public QuestId Id { get; }
        public QuestStatus Status { get; }
    }

    public static class QuestCatalog
    {
        private static readonly QuestDefinition[] Definitions =
        {
            new QuestDefinition(
                QuestId.ReachMothersHouse,
                "quest.mothers_house.title",
                "quest.mothers_house.description.active",
                "quest.mothers_house.description.completed"),
            new QuestDefinition(
                QuestId.FindTheScarf,
                "quest.find_scarf.title",
                "quest.find_scarf.description.active",
                "quest.find_scarf.description.completed"),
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
