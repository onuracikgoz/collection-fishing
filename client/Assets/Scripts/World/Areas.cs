using UnityEngine;

namespace CollectionGame.World
{
    /// <summary>
    /// The outdoor area and the indoor venues (docs/protokol.md "Kapılar ve iç mekanlar").
    /// No message says where someone is: it is read from their position, here as on the
    /// server (server/src/rules/interiors.ts). Pure, no scene needed.
    /// </summary>
    public static class Areas
    {
        /// <summary>The area id of everything that is not inside a venue.</summary>
        public const string Outdoors = "";

        /// <summary>Server config DOORS.maxDistance (Öneri): how near a door's point one can use it.</summary>
        public const float DoorReach = 1.5f;

        /// <summary>A door as seen from one of its sides.</summary>
        public struct DoorSide
        {
            public string DoorId;
            public string InteriorId;
            /// <summary>The outside point (using it enters) or the inside point (using it leaves).</summary>
            public bool Entering;
            public Vector2 Point;
        }

        public static string At(Vector2 p)
        {
            foreach (var (id, area) in LakeMap.Interiors)
                if (p.x >= area.x && p.x < area.xMax && p.y >= area.y && p.y < area.yMax) return id;
            return Outdoors;
        }

        /// <summary>The rectangle of an area in server tiles; the outdoor area for an unknown id.</summary>
        public static RectInt Rect(string areaId)
        {
            foreach (var (id, area) in LakeMap.Interiors)
                if (id == areaId) return area;
            return new RectInt(0, 0, LakeMap.OutdoorSize.x, LakeMap.OutdoorSize.y);
        }

        /// <summary>Every door twice: its outside and its inside point.</summary>
        public static System.Collections.Generic.IEnumerable<DoorSide> Sides
        {
            get
            {
                foreach (var d in LakeMap.Doors)
                {
                    yield return new DoorSide { DoorId = d.id, InteriorId = d.interiorId, Entering = true, Point = d.outside };
                    yield return new DoorSide { DoorId = d.id, InteriorId = d.interiorId, Entering = false, Point = d.inside };
                }
            }
        }

        /// <summary>The door the player can use from where they stand: the nearest one on their side within reach.</summary>
        public static bool DoorInReach(Vector2 p, out DoorSide door)
        {
            var area = At(p);
            door = default;
            var best = DoorReach;
            var found = false;
            foreach (var side in Sides)
            {
                if ((side.Entering ? Outdoors : side.InteriorId) != area) continue;
                var d = Vector2.Distance(p, side.Point);
                if (d > best) continue;
                best = d;
                door = side;
                found = true;
            }
            return found;
        }

        /// <summary>A door point within <paramref name="radius"/> of a position, for the door animation of others.</summary>
        public static bool DoorNear(Vector2 p, float radius, out DoorSide door)
        {
            door = default;
            var best = radius;
            var found = false;
            foreach (var side in Sides)
            {
                var d = Vector2.Distance(p, side.Point);
                if (d > best) continue;
                best = d;
                door = side;
                found = true;
            }
            return found;
        }

        /// <summary>The outside point of a venue's main door (its first one in the map).</summary>
        public static bool MainDoor(string interiorId, out Vector2 outside)
        {
            foreach (var d in LakeMap.Doors)
            {
                if (d.interiorId != interiorId) continue;
                outside = d.outside;
                return true;
            }
            outside = default;
            return false;
        }

        /// <summary>
        /// Where a view of <paramref name="size"/> tiles starts along one axis: centred on the player,
        /// kept inside the area, and centred on the area when the area is smaller than the view.
        /// </summary>
        public static float ViewStart(float player, float size, float areaStart, float areaLength) =>
            areaLength > size ? Mathf.Clamp(player - size / 2f, areaStart, areaStart + areaLength - size) : areaStart + (areaLength - size) / 2f;
    }
}
