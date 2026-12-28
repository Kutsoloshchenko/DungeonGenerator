using System.Drawing;

namespace DungeonGenerator;

/// <summary>Chooses the shape of a room from those it can have on its floor. Planning step 8.</summary>
internal sealed class ShapeChooser(long seed, TypeRules rules, FloorGenerators generators)
{
    public void Choose(PlannedRoom room)
    {
        RoomRules rule = rules.GetRoom(room.Purpose);

        // A curved room needs a rectangle of 7x7, so it is not chosen if the range of the room does not allow that.
        Size largest = RoomPiece.GetLargest(rule);
        List<RoomShape> shapes = generators.Get(room.Floor).GetShapes(rule)
            .Where(shape => largest.Width >= RoomPlace.SmallestCurvedSide || !RoomPlace.IsCurved(shape))
            .DefaultIfEmpty(RoomShape.Rectangle)
            .ToList();

        room.Shape = SeededRandom.ForRoom(seed, GenerationStage.RoomShapes, room.Id).Pick(shapes);
    }
}
