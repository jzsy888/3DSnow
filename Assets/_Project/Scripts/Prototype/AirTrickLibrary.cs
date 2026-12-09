using System.Collections.Generic;

namespace SnowGame.Prototype
{
    internal sealed class AirTrickDefinition
    {
        public readonly AirTrick Id;
        public readonly string Name, Caption, Model;
        public readonly int Score;

        public AirTrickDefinition(AirTrick id, string name, string caption, string model = null, int score = 0)
        {
            Id = id;
            Name = name;
            Caption = caption;
            Model = model;
            Score = score;
        }
    }

    internal static class AirTrickLibrary
    {
        static readonly AirTrickDefinition[] entries =
        {
            new AirTrickDefinition(AirTrick.Grab, "METHOD", "METHOD"),
            new AirTrickDefinition(AirTrick.Spin180, "SWITCH 180", "SWITCH\n180"),
            new AirTrickDefinition(AirTrick.NoseGrab, "NOSE GRAB", "NOSE\nGRAB", "Nosegrab", 100),
            new AirTrickDefinition(AirTrick.BackFlip, "BACKFLIP", "BACK\nFLIP", "BackFlip", 200),
            new AirTrickDefinition(AirTrick.TailGrab, "TAIL GRAB", "TAIL\nGRAB", "TailGrab", 100),
            new AirTrickDefinition(AirTrick.IndyAir, "INDY AIR", "INDY\nAIR", "IndyAir", 100),
            new AirTrickDefinition(AirTrick.Melon, "MELON", "MELON", "Melon", 100),
            new AirTrickDefinition(AirTrick.Frontflip, "FRONTFLIP", "FRONT\nFLIP", "Frontflip", 200),
        };

        public static IReadOnlyList<AirTrickDefinition> Entries => entries;

        public static AirTrickDefinition Find(AirTrick trick)
        {
            int index = (int)trick - 1;
            return index >= 0 && index < entries.Length ? entries[index] : null;
        }
    }
}
