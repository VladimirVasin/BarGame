using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace BarPromenade
{
    // Restores the measured routing graph. Grounding still uses the active street surface.
    internal static class CitySectorBusRoutes
    {
        internal const string FileName = "bus-routes.bin";

        internal static IReadOnlyList<CityBusPlan> Read()
        {
            using var r = CitySectorArchive.Open(FileName);
            return Array.AsReadOnly(ReadList(r, ReadPlan));
        }

        private static T[] ReadList<T>(BinaryReader r, Func<BinaryReader, T> read)
        {
            var values = new T[r.ReadInt32()];
            for (int i = 0; i < values.Length; i++) values[i] = read(r);
            return values;
        }

        private static CityBusRouteNode ReadRouteNode(BinaryReader r) =>
            new CityBusRouteNode(
                r.ReadString(),
                r.ReadValue<Vector3>(),
                r.ReadValue<Vector3>(),
                r.ReadValue<RoadEdge>(),
                r.ReadValue<Vector2Int>(),
                r.ReadValue<Vector2Int>(),
                r.ReadArray<int>());

        private static CityBusRouteLink ReadRouteLink(BinaryReader r) =>
            new CityBusRouteLink(
                r.ReadString(),
                r.ReadInt32(),
                r.ReadInt32(),
                (CityBusRouteLinkKind)r.ReadInt32(),
                r.ReadValue<Vector2Int>(),
                r.ReadArray<CityBusPathSample>(),
                r.ReadSingle(),
                r.ReadValue<CityBusClearanceResult>());

        private static CityBusSpawnAnchor ReadSpawnAnchor(BinaryReader r) =>
            new CityBusSpawnAnchor(
                r.ReadString(),
                r.ReadInt32(),
                r.ReadSingle(),
                r.ReadValue<Vector3>(),
                r.ReadValue<Vector3>(),
                r.ReadValue<RoadEdge>());

        private static CityBusStopDescriptor ReadStopDescriptor(BinaryReader r) =>
            new CityBusStopDescriptor(
                r.ReadString(),
                r.ReadString(),
                r.ReadString(),
                r.ReadInt32(),
                r.ReadSingle(),
                (CityDistrictKind)r.ReadInt32(),
                r.ReadValue<Vector3>(),
                r.ReadValue<Vector3>(),
                r.ReadInt32(),
                r.ReadSingle(),
                r.ReadValue<Vector3>(),
                r.ReadValue<Vector3>(),
                r.ReadValue<RoadEdge>(),
                (CityBusStopTargetKind)r.ReadInt32(),
                r.ReadString(),
                r.ReadValue<Vector2Int>());

        private static CityBusClearanceFailure ReadClearanceFailure(BinaryReader r) =>
            new CityBusClearanceFailure(
                r.ReadString(),
                r.ReadValue<RoadEdge>(),
                r.ReadValue<RoadEdge>(),
                r.ReadValue<Vector2Int>(),
                r.ReadValue<Vector2Int>(),
                r.ReadValue<Vector2Int>(),
                (CityBusRouteLinkKind)r.ReadInt32(),
                r.ReadArray<CityBusPathSample>(),
                r.ReadSingle(),
                r.ReadValue<CityBusClearanceResult>());

        private static CityBusPlan ReadPlan(BinaryReader r) =>
            new CityBusPlan(
                r.ReadInt32(),
                r.ReadInt32(),
                r.ReadUInt32(),
                r.ReadString(),
                r.ReadArray<int>(),
                r.ReadSingle(),
                r.ReadSingle(),
                CityBusDesignVehicle.Default,
                ReadList(r, ReadRouteNode),
                ReadList(r, ReadRouteLink),
                ReadList(r, ReadSpawnAnchor),
                ReadList(r, ReadStopDescriptor),
                ReadList(r, ReadClearanceFailure),
                r.ReadInt32(),
                r.ReadInt32());

#if UNITY_EDITOR
        internal static void Write(BinaryWriter w, IReadOnlyList<CityBusPlan> routes) => WriteList(w, routes, WritePlan);

        private static void WriteList<T>(BinaryWriter w, IReadOnlyList<T> values, Action<BinaryWriter, T> write)
        {
            w.Write(values.Count);
            foreach (var value in values) write(w, value);
        }

        private static void WriteRouteNode(BinaryWriter w, CityBusRouteNode value)
        {
            w.Write(value.Id);
            w.WriteValue(value.Position);
            w.WriteValue(value.Forward);
            w.WriteValue(value.RoadEdge);
            w.WriteValue(value.FromGridNode);
            w.WriteValue(value.ToGridNode);
            w.WriteArray(value.OutgoingLinkIndices.ToArray());
        }

        private static void WriteRouteLink(BinaryWriter w, CityBusRouteLink value)
        {
            w.Write(value.Id);
            w.Write(value.FromNodeIndex);
            w.Write(value.ToNodeIndex);
            w.Write((int)value.Kind);
            w.WriteValue(value.JunctionNode);
            w.WriteArray(value.Samples.ToArray());
            w.Write(value.MinimumTurnRadius);
            w.WriteValue(value.Clearance);
        }

        private static void WriteSpawnAnchor(BinaryWriter w, CityBusSpawnAnchor value)
        {
            w.Write(value.Id);
            w.Write(value.LinkIndex);
            w.Write(value.DistanceAlongLink);
            w.WriteValue(value.Position);
            w.WriteValue(value.Forward);
            w.WriteValue(value.RoadEdge);
        }

        private static void WriteStopDescriptor(BinaryWriter w, CityBusStopDescriptor value)
        {
            w.Write(value.Id);
            w.Write(value.SourceDecorationId);
            w.Write(value.NameLocalizationKey);
            w.Write(value.SequenceIndex);
            w.Write(value.DistanceAlongLoop);
            w.Write((int)value.District);
            w.WriteValue(value.ShelterPosition);
            w.WriteValue(value.RoadsideForward);
            w.Write(value.LinkIndex);
            w.Write(value.DistanceAlongLink);
            w.WriteValue(value.Position);
            w.WriteValue(value.Forward);
            w.WriteValue(value.RoadEdge);
            w.Write((int)value.TargetKind);
            w.Write(value.TargetId);
            w.WriteValue(value.TargetCell);
        }

        private static void WriteClearanceFailure(BinaryWriter w, CityBusClearanceFailure value)
        {
            w.Write(value.Id);
            w.WriteValue(value.FromRoadEdge);
            w.WriteValue(value.ToRoadEdge);
            w.WriteValue(value.FromGridNode);
            w.WriteValue(value.JunctionNode);
            w.WriteValue(value.ToGridNode);
            w.Write((int)value.Kind);
            w.WriteArray(value.Samples.ToArray());
            w.Write(value.MinimumTurnRadius);
            w.WriteValue(value.Clearance);
        }

        private static void WritePlan(BinaryWriter w, CityBusPlan value)
        {
            w.Write(value.LayoutSeed);
            w.Write(value.DecorationSeed);
            w.Write(value.StableSeed);
            w.Write(value.RouteId);
            w.WriteArray(value.OrderedLinkIndices.ToArray());
            w.Write(value.LoopLength);
            w.Write(value.LaneCenterOffset);
            WriteList(w, value.Nodes, WriteRouteNode);
            WriteList(w, value.Links, WriteRouteLink);
            WriteList(w, value.SpawnAnchors, WriteSpawnAnchor);
            WriteList(w, value.Stops, WriteStopDescriptor);
            WriteList(w, value.ClearanceFailures, WriteClearanceFailure);
            w.Write(value.StreetStateCount);
            w.Write(value.ClearanceAcceptedLinkCount);
        }

#endif
    }
}
