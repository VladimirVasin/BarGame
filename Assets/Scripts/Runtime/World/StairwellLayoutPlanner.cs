using UnityEngine;

namespace BarPromenade
{
    public static class StairwellLayoutPlanner
    {
        public const int StepsPerFlight = 10;
        public const float StepRise = 1.6f / StepsPerFlight;
        public const float StepDepth = 0.30f;
        public const float FlightWidth = 1.65f;

        public static StairwellLayoutPlan Generate(bool isCorrupted = false)
        {
            if (isCorrupted) return DistortedAscent();
            var lower = new StairwellFlightPlan("street-to-middle", new Vector2(-1.05f, -2.3f),
                Vector2.up, 0f, StepsPerFlight, StepRise, StepDepth, FlightWidth);
            var home = new StairwellFlightPlan("middle-to-apartment", new Vector2(1.05f, .7f),
                Vector2.down, 1.6f, StepsPerFlight, StepRise, StepDepth, FlightWidth);
            var upper = new StairwellFlightPlan("gated-third-floor", lower.Start, Vector2.up,
                3.2f, StepsPerFlight, StepRise, StepDepth, FlightWidth);
            // Expand each approach beyond the slab seam by two capsule radii.
            Rect hall = Rect.MinMaxRect(-4.18f, -4.68f, 4.18f, -2.3f);
            Rect left = Rect.MinMaxRect(-1.875f, -3.02f, -.225f, 1.42f);
            // From the masonry to the outer edge of the upper flight's corner post.
            const float gateLeft = -1.9f, gateRight = -.17f + .0425f;
            var plan = new StairwellLayoutPlan(new Vector2(8.6f, 9.6f), 9.36f, 0, 1.6f, 3.2f,
                hall, left, Rect.MinMaxRect(-1.9f, .7f, 1.9f, 2.6f),
                Rect.MinMaxRect(.225f, -3.02f, 1.875f, 1.42f), hall, left,
                lower, home, upper, new Vector3(-1.05f, .14f, -3.78f),
                new Vector3(3.18f, 3.34f, -3.72f), new Vector3(-1.45f, 1.02f, -4.44f),
                new Vector3(1.62f, 2.04f, .68f), new Vector3(3.82f, 4.22f, -3.72f),
                new Vector3(.7f, 2.04f, 1.4f),
                new Bounds(new Vector3((gateLeft + gateRight) * .5f, 4.68f, -2.36f),
                    new Vector3(gateRight - gateLeft, 2.96f, .10f)));
            StairwellLayoutValidator.ValidateOrThrow(plan);
            return plan;
        }

        // The broken shaft and its scripted cameras meet the original 16-tread runway.
        private static StairwellLayoutPlan DistortedAscent()
        {
            const int steps = 16;
            const float street = 0f;
            const float middle = 1.6f;
            const float apartment = 3.2f;
            const float leftFlightX = -1.45f;
            const float rightFlightX = 1.45f;
            const float flightStartZ = -3.04f;
            const float flightEndZ = 0.8f;

            Rect streetLobby =
                Rect.MinMaxRect(-4.05f, -4.50f, 4.05f, -3.04f);
            Rect lowerFlight =
                Rect.MinMaxRect(-2.225f, -3.76f, -0.675f, 1.52f);
            Rect middleLanding =
                Rect.MinMaxRect(-2.225f, 0.8f, 2.225f, 2.25f);
            Rect apartmentFlight =
                Rect.MinMaxRect(0.675f, -3.76f, 2.225f, 1.52f);
            Rect apartmentLanding =
                Rect.MinMaxRect(-2.40f, -4.40f, 4.05f, -3.04f);
            Rect upperFlight =
                Rect.MinMaxRect(-2.225f, -3.76f, -0.675f, 1.52f);

            var lower = new StairwellFlightPlan(
                "street-to-middle",
                new Vector2(leftFlightX, flightStartZ),
                Vector2.up,
                street,
                steps,
                1.6f / steps,
                .24f,
                1.55f);
            var toApartment = new StairwellFlightPlan(
                "middle-to-apartment",
                new Vector2(rightFlightX, flightEndZ),
                Vector2.down,
                middle,
                steps,
                1.6f / steps,
                .24f,
                1.55f);
            var upper = new StairwellFlightPlan(
                "opened-upper-flight",
                new Vector2(leftFlightX, flightStartZ),
                Vector2.up,
                apartment,
                steps,
                1.6f / steps,
                .24f,
                1.55f);

            var plan = new StairwellLayoutPlan(
                new Vector2(8.6f, 9.6f),
                7.30f,
                street,
                middle,
                apartment,
                streetLobby,
                lowerFlight,
                middleLanding,
                apartmentFlight,
                apartmentLanding,
                upperFlight,
                lower,
                toApartment,
                upper,
                new Vector3(-1.45f, 0.14f, -3.78f),
                new Vector3(3.18f, 3.34f, -3.72f),
                new Vector3(-1.45f, 1.02f, -4.44f),
                new Vector3(1.62f, 2.04f, 0.68f),
                new Vector3(3.82f, 4.22f, -3.72f),
                new Vector3(0.70f, 2.04f, 1.40f),
                new Bounds(new Vector3(-1.45f, 4.20f, -.75f), new Vector3(1.72f, 2f, .70f)),
                true);
            StairwellLayoutValidator.ValidateOrThrow(plan);
            return plan;
        }
    }
}
