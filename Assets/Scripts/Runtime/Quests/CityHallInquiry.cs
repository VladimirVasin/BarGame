namespace BarPromenade
{
    internal static class CityHallInquiry
    {
        internal const int Information = -1, Collection = -2;
        private const QuestId Id = QuestId.MedicalInsurance;
        internal static readonly string[] Names =
        {
            "Буров С. Г.", "Ермолова Л. И.", "Долин И. К.", "Носов Р. И.", "Щукина Н. П.", "Горин В. Н.", "Семёнова Е. А.", "Конов М. А.",
            "Фомин Д. Л.", "Зимина М. К.", "Озеров Ю. С.", "Усов П. С.", "Кулагина А. В.", "Круглов Б. П.",
            "Лапина В. П.", "Кириллов О. Т.", "Сазонова З. А.", "Баранов А. А.", "Никитин Н. В.", "Майская Г. А.", "Лапина В. И.",
            "Вдовин Р. И.", "Игнатьева П. С.", "Гущин Ф. М.",
            "Степанов К. Е.", "Соколова Л. Р.", "Сидоров М. В.", "Белов О. М.", "Титова И. Л.", "Быкова Т. Д."
        };
        private static readonly int[] Route = { 6, 13, 20, 23, 29, Collection };
        private static readonly string[] Descriptions = { "quest.hall.0", "quest.hall.1", "quest.hall.2",
            "quest.hall.3", "quest.hall.4", "quest.hall.5" };
        internal static string Description(int step) => Descriptions[step];

        // -1 before the first button, 0–5 while active, 6 once the answer was heard.
        internal static int Step
        {
            get
            {
                var entries = GameSessionState.Quests;
                for (int i = 0; i < entries.Count; i++)
                    if (entries[i].Id == Id)
                        return entries[i].Status == QuestStatus.Completed ? Route.Length : entries[i].Step;
                return -1;
            }
        }

        internal static void Heard(int desk, int expected)
        {
            if (Step != expected) return;
            if (expected < 0)
            {
                if (desk == Information) GameSessionState.TryActivateQuest(Id);
                return;
            }
            if (expected >= Route.Length || desk != Route[expected]) return;
            if (desk == Collection) GameSessionState.TryCompleteQuest(Id);
            else GameSessionState.AdvanceInsurance(expected);
        }

        // Negative line numbers are the hero's side of the exchange.
        internal static DialogueGraph At(int desk, int step) => desk switch
        {
            Information when step < 0 => Lines(desk, -1, 0, -2, 1, -3, 2),
            Information => Lines(desk, step == 5 ? 3 : step == 6 ? 9 : 8),
            Collection when step == 5 => Lines(desk, 4, -5, 5, -6, 6),
            Collection => Lines(desk, step == 6 ? 9 : 7),
            6 => step < 0 ? Lines(desk, 2) : Lines(desk, 0, 1),
            13 => step < 1 ? Lines(desk, 2) : Lines(desk, 0, 1),
            20 => step < 2 ? Lines(desk, 2) : Lines(desk, 0, 1),
            23 => step < 3 ? Lines(desk, 3) : Lines(desk, 0, 1, 2),
            29 => step < 4 ? Lines(desk, 3) : Lines(desk, 0, 1, -4, 2),
            _ => Lines(desk, 0)
        };

        private static DialogueGraph Lines(int desk, params int[] lines)
        {
            string prefix = desk < 0 ? "hall.say.counter." : "hall.say." + desk + ".";
            var nodes = new DialogueNode[lines.Length + 1];
            for (int i = 0; i < lines.Length; i++)
            {
                int line = lines[i];
                nodes[i] = DialogueNode.Line(i.ToString(), line < 0 ? DialogueSpeaker.Hero : DialogueSpeaker.Npc,
                    line < 0 ? "hall.say.hero." + (-1 - line) : prefix + line, (i + 1).ToString());
            }
            nodes[^1] = DialogueNode.End(lines.Length.ToString());
            return new DialogueGraph("0", nodes);
        }
    }
}
