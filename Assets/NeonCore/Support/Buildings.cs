using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    // Minimal piece of Swift Systems/Interiors.swift: building doors on the street, which the crowd
    // walks in and out of. Interiors, rooms, services and the Solara State shops are not ported yet.

    /// <summary>Buildings with an inside.</summary>
    public enum BuildingID
    {
        HarborSavings, BoltAndBarrel, SafehouseGarage, SpinCity, PixelPalace, Inkwell, ThreadAndNeon,
        SharpLine, Apartment, BubbleBay, ChromeAndCandy, RedwoodWheel, SteamvaleTune, CinderCollision,
        StarlineWrap, IronTide,
    }

    public enum DoorSide { North, South, East, West }

    /// <summary>Where a building's door is on the street and where you come back out (the interior,
    /// service and business links of the Swift type are not ported).</summary>
    public sealed class BuildingDefinition
    {
        public readonly BuildingID Id;
        public readonly string Name;
        /// <summary>The district it stands in (`District.Name`).</summary>
        public readonly string DistrictName;
        /// <summary>The patch of sidewalk in front of the door where ENTER shows (world points).</summary>
        public readonly Rect Doorstep;
        /// <summary>The building's footprint on the street map.</summary>
        public readonly Rect Footprint;
        /// <summary>Where the player stands, and which way they face, when they come back out.</summary>
        public readonly Vec2 ExitPoint;
        public readonly double ExitHeading;

        public BuildingDefinition(BuildingID id, string name, string districtName, Rect doorstep, Rect footprint,
                                  Vec2 exitPoint, double exitHeading)
        {
            Id = id;
            Name = name;
            DistrictName = districtName;
            Doorstep = doorstep;
            Footprint = footprint;
            ExitPoint = exitPoint;
            ExitHeading = exitHeading;
        }

        /// <summary>Which face of the building the door is in (the side its doorstep is on).</summary>
        public DoorSide DoorSide
        {
            get
            {
                var s = Doorstep.Center;
                if (s.X > Footprint.MaxX) return DoorSide.East;
                if (s.X < Footprint.MinX) return DoorSide.West;
                return s.Y > Footprint.Center.Y ? DoorSide.North : DoorSide.South;
            }
        }

        public bool DoorFacesNorth => DoorSide == DoorSide.North;

        /// <summary>The middle of the door on the building's wall (world points).</summary>
        public Vec2 DoorPoint
        {
            get
            {
                switch (DoorSide)
                {
                    case DoorSide.North: return new Vec2(Doorstep.Center.X, Footprint.MaxY);
                    case DoorSide.South: return new Vec2(Doorstep.Center.X, Footprint.MinY);
                    case DoorSide.East: return new Vec2(Footprint.MaxX, Doorstep.Center.Y);
                    default: return new Vec2(Footprint.MinX, Doorstep.Center.Y);
                }
            }
        }
    }

    public static class Buildings
    {
        /// <summary>Every building with an inside (Port Aurora Docks only for now; Solara State's shops
        /// need the Solara map, which isn't ported).</summary>
        public static readonly IReadOnlyList<BuildingDefinition> All = BuildAll();

        static List<BuildingDefinition> BuildAll()
        {
            var docks = District.PortAuroraDocks;
            var step = docks.RectOf(14, 15, 22, 22);
            var shopStep = docks.RectOf(14, 15, 30, 31);
            var garageStep = docks.RectOf(21, 21, 18, 18);
            // Doors on the north face come out above the doorstep facing north; south faces, below.
            BuildingDefinition North(BuildingID id, string name, Rect s, Rect footprint) =>
                new BuildingDefinition(id, name, docks.Name, s, footprint, new Vec2(s.Center.X, s.Center.Y + 8), Math.PI / 2);
            BuildingDefinition South(BuildingID id, string name, Rect s, Rect footprint) =>
                new BuildingDefinition(id, name, docks.Name, s, footprint, new Vec2(s.Center.X, s.Center.Y - 8), -Math.PI / 2);
            var apartmentStep = docks.RectOf(20, 20, 24, 25);
            return new List<BuildingDefinition>
            {
                North(BuildingID.HarborSavings, "Harbor Savings", step, docks.RectOf(13, 14, 23, 26)),
                North(BuildingID.BoltAndBarrel, "Bolt & Barrel", shopStep, docks.RectOf(14, 15, 32, 32)),
                South(BuildingID.SafehouseGarage, "Safehouse Garage", garageStep, docks.RectOf(20, 22, 17, 17)),
                North(BuildingID.SpinCity, "Spin City Laundromat", docks.RectOf(5, 6, 30, 30), docks.RectOf(5, 6, 31, 32)),
                South(BuildingID.PixelPalace, "Pixel Palace", docks.RectOf(7, 8, 34, 34), docks.RectOf(7, 8, 32, 33)),
                South(BuildingID.Inkwell, "Inkwell Print Shop", docks.RectOf(21, 22, 34, 34), docks.RectOf(21, 22, 31, 33)),
                South(BuildingID.ThreadAndNeon, "Thread & Neon", docks.RectOf(15, 16, 27, 27), docks.RectOf(15, 16, 24, 26)),
                North(BuildingID.SharpLine, "Sharp Line Barbers", docks.RectOf(7, 8, 30, 30), docks.RectOf(7, 8, 31, 31)),
                new BuildingDefinition(BuildingID.Apartment, "Harbor View Apts", docks.Name, apartmentStep,
                                       docks.RectOf(21, 22, 23, 26),
                                       new Vec2(apartmentStep.Center.X - 8, apartmentStep.Center.Y), Math.PI),
                North(BuildingID.BubbleBay, "Bubble Bay Car Wash", docks.RectOf(8, 9, 18, 18), docks.RectOf(8, 9, 19, 19)),
                North(BuildingID.IronTide, "Iron Tide Gym", docks.RectOf(30, 31, 22, 22), docks.RectOf(30, 31, 23, 24)),
            };
        }

        public static BuildingDefinition With(BuildingID id) => All.First(b => b.Id == id);

        /// <summary>Swift `Buildings.all(in:)`.</summary>
        public static List<BuildingDefinition> AllIn(District district) =>
            All.Where(b => b.DistrictName == district.Name || (district.Embeds != null && b.DistrictName == district.Embeds)).ToList();
    }
}
