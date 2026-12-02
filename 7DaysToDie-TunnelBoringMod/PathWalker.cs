using System;

namespace TunnelBoringMod
{
    /// <summary>A voxel coordinate (engine-independent so the path logic can be tested outside the game).</summary>
    public struct Cell : IEquatable<Cell>
    {
        public int X, Y, Z;

        public Cell(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool Equals(Cell o) => X == o.X && Y == o.Y && Z == o.Z;
        public override bool Equals(object obj) => obj is Cell c && Equals(c);
        public override int GetHashCode() => (X * 397 ^ Y) * 397 ^ Z;
        public override string ToString() => X + "," + Y + "," + Z;
    }

    /// <summary>
    /// Walks the centerline of a <see cref="BoreProgram"/> one voxel at a time. Position is tracked in floating
    /// point and advanced in half-metre micro steps, then rounded to a cell, so consecutive cells never differ by
    /// more than 1 on any axis (straights, diagonals, arcs and slopes all come out connected).
    /// Yaw: 0 = north (+Z), 90 = east (+X). The walker is plain data so it can be persisted later.
    /// </summary>
    public sealed class PathWalker
    {
        private const double Micro = 0.5;
        private const double Eps = 1e-9;

        private readonly BoreProgram program;

        // Persistable state.
        public int SegIndex;
        public double SegProgress;       // metres (Go), horizontal metres (Slope), degrees turned (Turn)
        public double X, Y, Z, Yaw;
        public Cell Current;
        public bool Done;
        public Segment StepSegment;      // the segment the most recent micro-step belonged to (the cell that just changed came from it)
        public double Pitch;             // degrees, for display
        public long CellsWalked;
        public bool LastWasManhole;      // the last cell returned by TryNext came from an M (manhole) segment
        public bool LastManholeDown;     // ... and that manhole goes down (MD)

        /// <summary>When set, TryNext returns false (without finishing) as soon as the next segment to walk is a manhole, so the caller can hand it to a shaft job.</summary>
        public bool StopAtManhole;

        private bool segStarted;

        // A straight diagonal run is walked by whole diagonal cells (both axes change together). Rounding X and Z on their own makes the path
        // jog sideways and back now and then (a wider bore on one side), so the cells of a diagonal run come from one scalar instead.
        private bool diagStep;           // the micro-step just taken is part of a straight diagonal run
        private bool diagOn;
        private int diagX0, diagZ0, diagSx, diagSz;

        /// <summary>Whether the current segment has begun (needed to restore a saved walker mid-segment).</summary>
        public bool SegmentStarted { get { return segStarted; } set { segStarted = value; } }

        public PathWalker(BoreProgram program, Cell start, double startYaw)
        {
            this.program = program;
            X = start.X;
            Y = start.Y;
            Z = start.Z;
            Yaw = Normalise(startYaw);
            Current = start;
            Done = program.Segments.Count == 0;
            SkipDisabled();
        }

        /// <summary>Move past segments that are switched off (also after the flags were changed on a stopped job).</summary>
        public void SkipDisabled()
        {
            while (!Done && program.Segments[SegIndex].Disabled)
            {
                SegIndex++;
                SegProgress = 0;
                segStarted = false;
                if (SegIndex >= program.Segments.Count)
                {
                    Done = true;
                }
            }
        }

        /// <summary>Advance to the next distinct cell. Returns false when the program is complete.</summary>
        public bool TryNext(out Cell cell)
        {
            cell = Current;
            while (!Done)
            {
                var cur = program.Segments[SegIndex];
                var manhole = cur.Kind == SegmentKind.Go && (cur.Dir == GoDir.Manhole || cur.Dir == GoDir.ManholeDown);
                var manholeDown = manhole && cur.Dir == GoDir.ManholeDown;
                if (StopAtManhole && manhole && !segStarted)
                {
                    return false; // not Done: the caller sees a manhole segment waiting
                }

                diagStep = false;
                MicroStep();
                var c = diagStep
                    ? new Cell(diagX0 + diagSx * Round(Math.Abs(X - diagX0)), Round(Y), diagZ0 + diagSz * Round(Math.Abs(Z - diagZ0)))
                    : new Cell(Round(X), Round(Y), Round(Z));
                if (!c.Equals(Current))
                {
                    Current = c;
                    cell = c;
                    CellsWalked++;
                    LastWasManhole = manhole;
                    LastManholeDown = manholeDown;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Step one cell further along the current heading without consuming the program (the tunnel is bored a little longer before a shaft is attached). Returns the new cell.</summary>
        public Cell Nudge()
        {
            var rad = Yaw * Math.PI / 180.0;
            X += Math.Round(Math.Sin(rad));
            Z += Math.Round(Math.Cos(rad));
            Current = new Cell(Round(X), Round(Y), Round(Z));
            CellsWalked++;
            LastWasManhole = false;
            LastManholeDown = false;
            return Current;
        }

        /// <summary>A slope that cannot go on (bedrock below, the surface above): put the walker back on the cell the machine stands on and drop the rest of the slope, so the next segment carries on from the new level.</summary>
        public void EndSlopeAt(Cell standing)
        {
            X = standing.X;
            Y = standing.Y;
            Z = standing.Z;
            Current = standing;
            SkipSegment();
        }

        /// <summary>Put the walker back at a cell it stood at, keeping the segment it is in (a step was refused after the walker had moved on into the next segment).</summary>
        public void MoveTo(Cell standing)
        {
            X = standing.X;
            Y = standing.Y;
            Z = standing.Z;
            Current = standing;
        }

        /// <summary>Drop the current segment without walking it (a manhole handed to a separate shaft job).</summary>
        public void SkipSegment()
        {
            if (!Done)
            {
                SegIndex++;
                SegProgress = 0;
                segStarted = false;
                diagOn = false;
                if (SegIndex >= program.Segments.Count)
                {
                    Done = true;
                }

                SkipDisabled();
            }
        }

        /// <summary>True while the current segment has no length (runs until a stop condition).</summary>
        public bool InUnlimitedSegment => !Done && program.Segments[SegIndex].Unlimited;

        private void MicroStep()
        {
            var seg = program.Segments[SegIndex];
            StepSegment = seg;
            switch (seg.Kind)
            {
                case SegmentKind.Go:
                    StepGo(seg);
                    break;
                case SegmentKind.Turn:
                    StepTurn(seg);
                    break;
                default:
                    StepSlope(seg);
                    break;
            }
        }

        private void StepGo(Segment seg)
        {
            if (!segStarted)
            {
                segStarted = true;
                if (seg.Dir != GoDir.Forward && seg.Dir != GoDir.Up && seg.Dir != GoDir.Down && seg.Dir != GoDir.Manhole && seg.Dir != GoDir.ManholeDown)
                {
                    Yaw = (int)(seg.Dir - GoDir.North) * 45.0;
                }

                Pitch = (seg.Dir == GoDir.Up || seg.Dir == GoDir.Manhole) ? 90 : (seg.Dir == GoDir.Down || seg.Dir == GoDir.ManholeDown) ? -90 : 0;
            }

            var amount = seg.Length == 0 ? Micro : Math.Min(Micro, seg.Length - SegProgress);
            var vertical = seg.Dir == GoDir.Up || seg.Dir == GoDir.Manhole || seg.Dir == GoDir.Down || seg.Dir == GoDir.ManholeDown;
            if (!vertical && Math.Abs((((Yaw % 90.0) + 90.0) % 90.0) - 45.0) < 0.5)
            {
                if (!diagOn)
                {
                    // the run starts on the cell the walker stands in (at most half a metre from where it was)
                    diagX0 = Current.X;
                    diagZ0 = Current.Z;
                    X = diagX0;
                    Z = diagZ0;
                    var hx = HeadingX(Yaw);
                    var hz = HeadingZ(Yaw);
                    diagSx = hx >= 0 ? 1 : -1;
                    diagSz = hz >= 0 ? 1 : -1;
                    diagOn = true;
                }

                diagStep = true;
            }
            else
            {
                diagOn = false;
            }

            if (seg.Dir == GoDir.Up || seg.Dir == GoDir.Manhole)
            {
                Y += amount;
            }
            else if (seg.Dir == GoDir.Down || seg.Dir == GoDir.ManholeDown)
            {
                Y -= amount;
            }
            else
            {
                X += HeadingX(Yaw) * amount;
                Z += HeadingZ(Yaw) * amount;
            }

            SegProgress += amount;
            if (seg.Length != 0 && SegProgress >= seg.Length - Eps)
            {
                NextSegment();
            }
        }

        private void StepTurn(Segment seg)
        {
            if (!segStarted)
            {
                segStarted = true;
                Pitch = 0;
            }

            var arcLeft = (seg.Angle - SegProgress) * Math.PI / 180.0 * seg.Radius;
            var amount = Math.Min(Micro, arcLeft);
            var dTheta = amount / seg.Radius * 180.0 / Math.PI * (seg.Left ? -1 : 1);
            var midYaw = Yaw + dTheta / 2;
            X += HeadingX(midYaw) * amount;
            Z += HeadingZ(midYaw) * amount;
            Yaw = Normalise(Yaw + dTheta);
            SegProgress += Math.Abs(dTheta);
            if (SegProgress >= seg.Angle - 1e-6)
            {
                NextSegment();
            }
        }

        private void StepSlope(Segment seg)
        {
            if (!segStarted)
            {
                segStarted = true;
                Pitch = Math.Atan2(seg.Rise, seg.Run) * 180.0 / Math.PI * (seg.Ascend ? 1 : -1);
                if (seg.Ascend)
                {
                    Y -= 0.5; // a climb runs first and steps up at the end of each run (a descent steps down first), so a tunnel has the same shape from either end
                }
            }

            var amount = seg.Length == 0 ? Micro : Math.Min(Micro, seg.Length - SegProgress);
            X += HeadingX(Yaw) * amount;
            Z += HeadingZ(Yaw) * amount;
            Y += (seg.Ascend ? 1 : -1) * amount * seg.Rise / seg.Run;
            SegProgress += amount;
            if (seg.Length != 0 && SegProgress >= seg.Length - Eps)
            {
                if (seg.Ascend)
                {
                    Y = Round(Y); // the half-metre offset ends here: the cell level is kept
                }

                NextSegment();
            }
        }

        private void NextSegment()
        {
            SegIndex++;
            SegProgress = 0;
            segStarted = false;
            diagOn = false;
            if (SegIndex >= program.Segments.Count)
            {
                Done = true;
            }

            SkipDisabled();
        }

        private static int Round(double v) => (int)Math.Floor(v + 0.5 + 1e-6);

        private static double Normalise(double yaw)
        {
            yaw %= 360.0;
            return yaw < 0 ? yaw + 360.0 : yaw;
        }

        private static double HeadingX(double yaw) => Snap(Math.Sin(yaw * Math.PI / 180.0));
        private static double HeadingZ(double yaw) => Snap(Math.Cos(yaw * Math.PI / 180.0));

        private static double Snap(double v)
        {
            if (Math.Abs(v) < 1e-9)
            {
                return 0;
            }

            if (Math.Abs(Math.Abs(v) - 1) < 1e-9)
            {
                return Math.Sign(v);
            }

            return v;
        }
    }
}
