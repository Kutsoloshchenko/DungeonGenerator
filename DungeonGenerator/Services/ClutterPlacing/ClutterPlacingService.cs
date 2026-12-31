using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Numerics;
using System.Text;

namespace DungeonGenerator
{
    internal class ClutterPlacingService(long seed, TypeRules rules, MapPlan plan, List<FurnishedRoom> furnished)
    {

        public void PlaceClutter()
        {
            foreach ((PlannedRoom room, FurnishedRoom place) in plan.Rooms.Zip(furnished))
            {
                RoomRules rule = rules.GetRoom(room.Purpose);
                room.Clutter = AddClutter(place, room.Squares, rule.Clutter, rule.ClutterFullness);
            }

            foreach ((PlannedCorridor hallway, FurnishedRoom place) in plan.Hallways.Zip(furnished.Skip(plan.Rooms.Count)))
            {
                hallway.Clutter = AddClutter(place, hallway.Squares, rules.HallwayClutter, rules.HallwayClutterFullness);
            }
        }


        private List<PlannedObject> AddClutter(FurnishedRoom room, HashSet<Point> squares, List<ObjectEntry> entries, IntRange coverage)
        {

            var clutter = new List<PlannedObject>();

            //we need to take into account the fullness of room - the more furniture the room has, the more clutter it produces
            // REASONING - the more furniture the room has (persentage wise) the more likely its to produce clutter

            SeededRandom random = SeededRandom.ForRoom(seed, GenerationStage.Clutter, room.Id);
            var entriesCopy = new List<ObjectEntry>(entries);

            int min = (room.CoveredSquares * 100) / room.SquareCount;

            if (coverage.Min.HasValue && min < coverage.Min.Value)
            {
                min = coverage.Min.Value;
            }

            // if we dont have max at this point does it go to min only? Might want to generate a number before hand, from min to 100
            int targetPercent = random.NextInt(min, coverage.Max ?? min);

            // I moved it to the below in line expression, but we might want to return it for readability
            // lets calculate all availible surface pixels
            // int numberOfSurfacePoints = room.GetSurfacePoints(true);
            // int numberOfFreePoints = room.SquareCount - room.CoveredSquares;

            // lets calculate how many pixels of clutter we want on the surfaces.

            int surfacePixelsToFill = (room.GetSurfacePoints(true) * targetPercent) / 100;
            int floorPixelsToFill = ((room.SquareCount - room.CoveredSquares) * targetPercent) / 100;

            int itemSize = 1; // i should set the clutter to have fixed size but i dont feel like messing with Object.json right now. Maybe it wont allow it to be next to each other then? Ill check

            while ((surfacePixelsToFill > 0) || (floorPixelsToFill > 0) && entriesCopy.Any())
            {
                // lets pick a random one
                ObjectEntry picked = random.PickWeighted(entriesCopy, entry => entry.Weight);

                // so far all our entries in "AnyOf" is a single item, we should maybe change AnyOf to Name and just be a string.

                var itemName = picked.AnyOf.FirstOrDefault();

                var place = room.FindClutterPlace(itemName, itemSize, random);

                if (place == null)
                {
                    // so we cant add this type of object
                    entriesCopy.Remove(picked);
                    continue;
                }

                room.AddClutter(place);

                if (place.Item.Contains("surface"))
                {
                    surfacePixelsToFill--;
                }
                else
                {
                    floorPixelsToFill--;
                }

            }

            return room.Clutter;

        }

    }
}
