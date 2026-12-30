using System;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>What each kind of work costs, in generic units. The numbers are placeholders until the live game has real prices (blocks, fuel, time): only these weights change then. Game-free.</summary>
    internal sealed class RoadCostWeights
    {
        public double Width = 6;               // paved width, blocks
        public double CutPerBlock = 1.0;       // one block of ground taken away
        public double FillPerBlock = 1.5;      // one block of ground brought in
        public double PavingPerBlock = 0.5;    // one block of road surface
        public double TunnelArea = 20;         // cross-section of the bore, blocks
        public double TunnelPerBlock = 1.5;    // one block dug out of a tunnel
        public double PortalMetres = 60;       // what one tunnel mouth costs (the portal and the way down to it), as metres of tunnel: keeps two tunnels with a short gap one tunnel
        public double SteepnessPenalty = 2;        // extra cost per metre, in metres of paving, of a grade at the limit squared: how much a road avoids steep ground
        public double ExistingRoadFactor = 0.15;   // the share of a new road's paving and earthwork that is still needed along a road or trail that is already there

        public RoadCostWeights Copy() { return (RoadCostWeights)MemberwiseClone(); }

        /// <summary>The paving of one metre of road: also the unit the search measures its comfort penalties (hazard, steepness, turns) in.</summary>
        public double SurfacePerMetre { get { return Math.Max(0.01, Width * PavingPerBlock); } }

        public double TunnelPerMetre { get { return Math.Max(0.01, TunnelArea * TunnelPerBlock); } }

        public double PortalCost { get { return PortalMetres * TunnelPerMetre; } }

        /// <summary>The search's estimate of the earthwork on one lattice step: the road is levelled across a side slope (half the cross-section cut, half filled), and a bump along it is shaved. The real figure is worked out afterwards from the solved profile.</summary>
        public double EarthworkOfStep(double length, double crossSlope, double rise)
        {
            var s = Math.Min(1.0, Math.Abs(crossSlope));
            var across = Width * Width * s / 4 * length;
            var along = 0.25 * Math.Abs(rise) * Width * length / Math.Max(length, 1);
            return (across + along) * (CutPerBlock + FillPerBlock) / 2;
        }
    }

    /// <summary>The quantities of a planned road and what they cost.</summary>
    internal sealed class RoadCostBreakdown
    {
        public double Cut, Fill, Paving, Tunnel;   // blocks
        public int Portals;                        // tunnel mouths

        public void Add(RoadCostBreakdown other)
        {
            Cut += other.Cut;
            Fill += other.Fill;
            Paving += other.Paving;
            Tunnel += other.Tunnel;
            Portals += other.Portals;
        }

        public double Total(RoadCostWeights w)
        {
            return Cut * w.CutPerBlock + Fill * w.FillPerBlock + Paving * w.PavingPerBlock + Tunnel * w.TunnelPerBlock + Portals * w.PortalCost;
        }

        public string Text(RoadCostWeights w)
        {
            var sb = new StringBuilder();
            sb.Append("cost ").Append((int)Math.Round(Total(w))).Append(" units (cut ").Append((int)Math.Round(Cut * w.CutPerBlock)).Append(", fill ").Append((int)Math.Round(Fill * w.FillPerBlock))
                .Append(", paving ").Append((int)Math.Round(Paving * w.PavingPerBlock));
            if (Tunnel > 0)
            {
                sb.Append(", tunnel ").Append((int)Math.Round(Tunnel * w.TunnelPerBlock));
                if (Portals > 0)
                {
                    sb.Append(", ").Append(Portals).Append(" portals ").Append((int)Math.Round(Portals * w.PortalCost));
                }

            }

            return sb.Append(')').ToString();
        }

        /// <summary>The quantities of a stretch of road of this length and width, with the cut and fill the profile solution gave.</summary>
        public static RoadCostBreakdown OfRoad(double length, double width, double cut, double fill)
        {
            return new RoadCostBreakdown { Cut = cut, Fill = fill, Paving = length * width };
        }

        public static RoadCostBreakdown OfTunnel(double length, RoadCostWeights w)
        {
            return new RoadCostBreakdown { Tunnel = length * w.TunnelArea };
        }
    }
}
