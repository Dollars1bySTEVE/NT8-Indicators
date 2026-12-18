using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Compile the actual callback/helper bodies with small feed stubs, without NT8 or SharpDX.
var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Indicators/LiquidityPulse.cs"));
var source = File.ReadAllText(path);
var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5));
var errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
if (errors.Length != 0)
    throw new Exception(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));
var indicator = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
    .Single(c => c.Identifier.Text == "LiquidityPulse");
var names = new HashSet<string>
{
    "DepthRow", "WallState", "ResidualZone", "ResidualZoneState", "OnMarketData", "OnMarketDepth",
    "HasValidQuotes", "SanitizeDepthLocked", "SanitizeDepthSideLocked", "GetPulledZoneFadeFactor",
    "IsPriceInVisibleWindowLocked", "AddResidualZoneLocked", "IsResidualZoneLive", "PruneEventHistoryLocked",
    "EventMarker", "WallFade", "LiquidityEventType", "InteractionWatch", "LevelInteraction",
    "InteractionLoggingEnabled", "InteractionFeedIssueLocked", "InterruptInteractionsLocked",
    "DiscoverInteractionLevelsLocked", "RegisterInteractionLevelLocked", "UpdateInteractionClockLocked",
    "ProcessInteractionTradeLocked", "UpdateInteractionDepthLocked", "GetInteractionSizeLocked",
    "EndInteractionObservationLocked", "CompleteInteractionHorizonsLocked", "LogInteractionLocked",
    "ResetBookLocked", "AdvanceClockLocked", "SessionLogAcceptsLocked", "InterruptInteractionsForTerminationLocked",
    "ExpireInteractionDeparturesLocked", "InteractionBookIssueLocked",
    "UpdateInteractionBookQualityLocked", "InteractionOverlapsQuoteEpisode", "TrackInteractionQuoteValidityLocked",
    "EndInteractionBookObservationsLocked",
    "ExpireInteractionObservationsLocked", "InteractionPendingLimit", "LogSnapshotLocked", "TopWallsText",
    "OnFeedRefreshTimer", "OnFeedRefresh", "OnTrailingDetection", "OnTrailingDetectionEvent",
    "UpdateReferenceLevelsAndProfiles", "AddProfileVolume", "RemoveProfileVolume", "ComputeValueArea",
    "GetWeekStart", "rthCumPv", "rthCumVol", "rthAnchorDate", "developingBarInRth", "currentSessionVwap",
    "sessionVwapModeSeries", "RthVwapStart", "RthVwapEnd"
};
var members = indicator.Members.Where(m => names.Contains(m switch
{
    MethodDeclarationSyntax method => method.Identifier.Text,
    BaseTypeDeclarationSyntax type => type.Identifier.Text,
    FieldDeclarationSyntax field when field.Declaration.Variables.Count == 1
        => field.Declaration.Variables[0].Identifier.Text,
    _ => ""
})).ToArray();
if (members.Length != names.Count)
    throw new Exception("A regression-tested member was renamed or removed.");
var fixture = """
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Linq;
enum MarketDataType { Bid, Ask, Last }
enum Operation { Add, Update, Remove }
enum State { Realtime, Historical, Terminated }
enum SessionPhase { Rth, PostClose }
class MarketDataEventArgs
{
    public MarketDataType MarketDataType;
    public DateTime Time;
    public double Price, Bid, Ask;
    public long Volume;
}
class MarketDepthEventArgs : MarketDataEventArgs
{
    public bool IsReset;
    public int Position;
    public Operation Operation;
}
class MasterInstrument
{
    public double TickSize = 0.25;
    public double RoundToTickSize(double value) { return Math.Round(value / TickSize) * TickSize; }
}
class InstrumentStub { public MasterInstrument MasterInstrument = new MasterInstrument(); }
static class Connection { public static object PlaybackConnection; }
namespace NinjaTrader.Core
{
    class GeneralOptionsStub { public TimeZoneInfo TimeZoneInfo; }
    static class Globals { public static GeneralOptionsStub GeneralOptions; }
}
class Series<T>
{
    public T Last;
    public T this[int barsAgo] { get { return Last; } set { Last = value; } }
}
class BarsStub { public bool IsFirstBarOfSession; }
class IndicatorStub
{
    protected virtual void OnMarketData(MarketDataEventArgs e) {}
    protected virtual void OnMarketDepth(MarketDepthEventArgs e) {}
}
static class FloatingPoint
{
    public static int ApproxCompare(this double a, double b) { return a.CompareTo(b); }
}
class LiquidityPulse : IndicatorStub
{
    int BarsInProgress;
    object bookLock = new object();
    InstrumentStub Instrument = new InstrumentStub();
    double lastBid = double.NaN, lastAsk = double.NaN, lastTradePrice = double.NaN;
    double sessionAggBuy, sessionAggSell;
    long processedTradeUpdates, ignoredSecondaryTradeUpdates;
    bool tradeQuotesInvalid, stale;
    State State = State.Realtime;
    SessionPhase phase = SessionPhase.Rth;
    bool EnableSessionLog, EnableInteractionLog = true, sessionLogFailed, loggingTerminationInterruptions;
    string interactionRunId = Guid.NewGuid().ToString("N");
    Dictionary<string, InteractionWatch> interactionWatches = new Dictionary<string, InteractionWatch>();
    List<LevelInteraction> interactions = new List<LevelInteraction>();
    static int[] interactionHorizons = { 30, 120, 600, 3600 };
    static int[] interactionBarriers = { 8, 16, 32 };
    const double InteractionQuoteInvalidGraceMilliseconds = 100;
    long interactionSequence, interactionLevelSequence;
    int interactionPendingPeak;
    long interactionCapacityInterruptions;
    DateTime lastSessionLogSnapshot;
    int SessionLogSnapshotSeconds = 5;
    DateTime lastInteractionTrade, lastInteractionDepth, lastClockTime;
    DateTime interactionQuoteInvalidSince;
    long interactionQuoteFlickersSuppressed, interactionQuoteFlickerMilliseconds;
    bool pendingDetection, crossClose;
    List<int> sweepCandidates = new List<int>();
    int KeyLevelProximityTicks = 2;
    double depthAgeSeconds;
    DateTime lastBidUpdate, lastAskUpdate, lastTradeUpdate, clock;
    List<DepthRow> askRows = new List<DepthRow>(), bidRows = new List<DepthRow>();
    Dictionary<double, WallState> askWalls = new Dictionary<double, WallState>();
    Dictionary<double, WallState> bidWalls = new Dictionary<double, WallState>();
    List<WallState> retiredAskWalls = new List<WallState>(), retiredBidWalls = new List<WallState>();
    int PulledZoneFadeMinutes = 15, LargePulledZoneFadeMinutes = 45;
    int WallMinAgeSeconds = 3, EventMarkerRetentionMinutes = 30, WallFadeDurationSeconds = 10;
    int ResidualZoneMaxMinutes = 120, TakenZoneFadeMinutes = 5;
    List<ResidualZone> residualZones = new List<ResidualZone>();
    List<EventMarker> eventMarkers = new List<EventMarker>();
    List<WallFade> wallFades = new List<WallFade>();
    int detectionCalls, processCalls, throughCalls, neutralCalls, refreshCalls;
    long eventTimeBinary;
    Action<object> queuedEvent;
    int queuedSeries = -1;
    List<string> logs = new List<string>();
    List<string> details = new List<string>();
    List<DateTime> logTimes = new List<DateTime>();
    void SetEventTime(DateTime time, bool depth) { clock = time; }
    DateTime FeedNow() { return clock; }
    DateTime TimerNow() { return clock; }
    bool CrossedSessionCloseLocked(DateTime previous, DateTime time) { return crossClose; }
    void ClearRecentTradesLocked() {}
    SessionPhase GetSessionPhase(DateTime time) { return phase; }
    string FindNearestKeyLevelLocked(double price, int ticks) { return "S-POC"; }
    bool IsBookStale() { return stale; }
    bool IsDepthOlderThan(double seconds) { return depthAgeSeconds > seconds; }
    void RunDetectionLocked(DateTime time, bool force) { detectionCalls++; }
    void ThrottledForceRefresh() { refreshCalls++; }
    void TriggerCustomEvent(Action<object> callback, int series, object state)
    { queuedEvent = callback; queuedSeries = series; }
    void RecordTradeThroughLocked(double price) { throughCalls++; }
    void UpdateResidualZoneTradesLocked(DateTime time, double price, double volume, int side) {}
    void ProcessTradeLocked(DateTime time, double price, double volume, int side)
    { processCalls++; if (side == 0) neutralCalls++; }
    void LogSessionLocked(DateTime time, string kind, string side, double price, long size, string detail)
    {
        // With the session log enabled, honor the indicator's real enqueue guard.
        if (EnableSessionLog && !SessionLogAcceptsLocked()) return;
        logs.Add(kind); details.Add(detail); logTimes.Add(time);
    }
    // Primary-bar inputs for the reference/profile/VWAP update path.
    static readonly TimeZoneInfo EasternTz = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
    DateTime[] Time = new DateTime[1];
    double[] Open = new double[1], High = new double[1], Low = new double[1], Close = new double[1], Volume = new double[1];
    int CurrentBar = -1, ValueAreaPercent = 70;
    bool IsFirstTickOfBar;
    BarsStub Bars = new BarsStub();
    DateTime currentDayDate = DateTime.MinValue, currentWeekStart = DateTime.MinValue;
    int lastSessionBarIndex = -1, developingBarIndex = -1;
    double currentDayOpen, currentDayHigh, currentDayLow, priorDayOpen, priorDayHigh, priorDayLow;
    double currentWeekOpen, currentWeekHigh, currentWeekLow, priorWeekOpen, priorWeekHigh, priorWeekLow;
    double currentSessionOpen, currentSessionHigh, currentSessionLow, priorSessionOpen, priorSessionHigh, priorSessionLow;
    double sessionCumPv, sessionCumVol, weeklyCumPv, weeklyCumVol;
    double developingBarPv, developingBarVolume, developingBarBucketPrice = double.NaN;
    SortedDictionary<double, double> sessionProfile = new SortedDictionary<double, double>();
    SortedDictionary<double, double> weeklyProfile = new SortedDictionary<double, double>();
    double sessionPoc, sessionVah, sessionVal, weeklyPoc, weeklyVah, weeklyVal;
    Series<double> sessionVwapSeries = new Series<double>(), weeklyVwapSeries = new Series<double>();
    void PrimaryTick(DateTime time, double price, double volume, bool newBar, bool firstOfSession)
    {
        if (newBar) CurrentBar++;
        IsFirstTickOfBar = newBar;
        Bars.IsFirstBarOfSession = firstOfSession;
        Time[0] = time;
        Open[0] = High[0] = Low[0] = Close[0] = price;
        Volume[0] = volume;
        UpdateReferenceLevelsAndProfiles();
    }
    static int assertions;
    static void Check(bool value, string message)
    { assertions++; if (!value) throw new Exception(message); }
    void Fresh(DateTime time)
    { lastBidUpdate = lastAskUpdate = lastTradeUpdate = time; }
    static LiquidityPulse InteractionFixture(DateTime now, bool isAsk)
    {
        var lp = new LiquidityPulse { EnableSessionLog = true, lastBid = 100, lastAsk = 100.25 };
        var rows = isAsk ? lp.askRows : lp.bidRows;
        rows.Add(new DepthRow { Price = 100, Size = 30 });
        rows.Add(new DepthRow { Price = isAsk ? 102 : 98, Size = 10 });
        lp.RegisterInteractionLevelLocked(100, isAsk, now.AddMinutes(-1), 30, 10, "WALL");
        return lp;
    }
    public static void Run()
    {
        DateTime now = new DateTime(2026, 10, 29, 22, 0, 0);
        var lp = new LiquidityPulse();
        lp.clock = now; lp.eventTimeBinary = 1;
        lp.OnFeedRefreshTimer(null);
        Check(lp.queuedEvent != null && lp.queuedSeries == 0 && lp.detectionCalls == 0,
            "Feed timer must dispatch to the primary series before touching detection");
        lp.queuedEvent(null);
        Check(lp.detectionCalls == 1 && lp.refreshCalls == 1,
            "Synchronized feed refresh runs detection and redraw");
        lp = new LiquidityPulse { clock = now, pendingDetection = true };
        lp.OnTrailingDetection(null);
        Check(lp.queuedEvent != null && lp.queuedSeries == 0 && lp.detectionCalls == 0,
            "Trailing timer must dispatch to the primary series before detection");
        lp.queuedEvent(null);
        Check(lp.detectionCalls == 1 && lp.refreshCalls == 1,
            "Synchronized trailing event runs pending detection");
        lp.State = State.Terminated;
        lp.queuedEvent(null);
        Check(lp.detectionCalls == 1 && lp.refreshCalls == 1,
            "A queued trailing event must not run after termination");
        lp = new LiquidityPulse { clock = now, eventTimeBinary = 1 };
        lp.OnFeedRefreshTimer(null);
        lp.State = State.Terminated;
        lp.queuedEvent(null);
        Check(lp.detectionCalls == 0 && lp.refreshCalls == 0,
            "A queued feed event must not run after termination");
        lp = new LiquidityPulse();
        var print = new MarketDataEventArgs { Time = now, MarketDataType = MarketDataType.Last,
            Price = 100.25, Bid = 100, Ask = 100.25, Volume = 25 };
        for (int series = 0; series < 3; series++)
        { lp.BarsInProgress = series; lp.OnMarketData(print); }
        Check(lp.sessionAggBuy == 25 && lp.processedTradeUpdates == 1
            && lp.ignoredSecondaryTradeUpdates == 2, "Primary trade must count once across three series");
        Check(lp.processCalls == 1 && lp.throughCalls == 1 && lp.detectionCalls == 1,
            "Secondary callbacks must not affect detection or trade-through tracking");
        lp.BarsInProgress = 0;
        lp.OnMarketData(print);
        Check(lp.sessionAggBuy == 50, "Genuine identical primary prints must not be deduplicated");
        print.Bid = 101; print.Ask = 99;
        lp.OnMarketData(print); lp.OnMarketData(print);
        Check(lp.sessionAggBuy == 50 && lp.sessionAggSell == 0 && lp.neutralCalls == 2,
            "Crossed quotes must not create classified volume");
        Check(lp.logs.Count == 1 && lp.logs[0] == "QUOTE_INVALID", "Invalid quote logging is transition-only");
        print.Bid = 100; print.Ask = 100.25;
        lp.OnMarketData(print);
        Check(lp.logs[1] == "QUOTE_RECOVERED", "Quote recovery must be logged");
        lp.lastBid = 100; lp.lastAsk = 100.25;
        print.Bid = 0; print.Ask = double.NaN;
        lp.OnMarketData(print);
        Check(lp.sessionAggBuy == 75 && lp.logs[2] == "QUOTE_INVALID",
            "Missing trade quotes must not fall back to cached quotes");
        print.Bid = 100; print.Ask = 100.25;
        Check(!HasValidQuotes(double.NaN, 101) && !HasValidQuotes(100, 100)
            && !HasValidQuotes(100, double.PositiveInfinity), "Reject invalid and locked quotes");

        lp = new LiquidityPulse();
        var depth = new MarketDepthEventArgs { Time = now, MarketDataType = MarketDataType.Ask,
            Operation = Operation.Add, Position = 0, Price = 101, Volume = 12 };
        for (int series = 0; series < 3; series++)
        { lp.BarsInProgress = series; lp.OnMarketDepth(depth); }
        Check(lp.askRows.Count == 1 && lp.detectionCalls == 1, "Depth positions must not be triplicated");
        lp.BarsInProgress = 0;
        lp.askRows[0].Price = 97;
        lp.askWalls[97] = new WallState { Price = 97, Active = true };
        lp.retiredAskWalls.Add(new WallState { Price = 97 });
        lp.askRows.Add(new DepthRow { Price = 102, Size = 20 });
        lp.bidRows.Add(new DepthRow { Price = 103, Size = 15 });
        lp.bidRows.Add(new DepthRow { Price = 99.5, Size = 15 });
        lp.lastBid = 100; lp.lastAsk = 100.25; lp.lastTradePrice = 100;
        lp.Fresh(now);
        lp.SanitizeDepthLocked(now);
        lp.Fresh(now.AddMilliseconds(999));
        lp.SanitizeDepthLocked(now.AddMilliseconds(999));
        Check(lp.askRows[0].Size == 12, "Transient crossings must survive the one-second grace");
        lp.Fresh(now.AddSeconds(1));
        lp.SanitizeDepthLocked(now.AddSeconds(1));
        Check(lp.askRows.Count == 2 && lp.askRows[0].Size == 0 && lp.askRows[1].Size == 20,
            "Invalidation must preserve positional indices");
        Check(lp.bidRows[0].Size == 0 && lp.bidRows[1].Size == 15, "Bid and ask checks must be symmetric");
        Check(lp.askWalls.Count == 0 && lp.retiredAskWalls.Count == 0,
            "Invalid walls must not emit disappearance events or become residual zones");
        Check(!lp.IsPriceInVisibleWindowLocked(lp.askRows, 97, true),
            "Invalidated rows must not count as visible zone tests");
        Check(lp.logs.Contains("DEPTH_INVALIDATED"), "Invalidation must be recorded");
        depth.Operation = Operation.Update; depth.Position = 1; depth.Price = 102.25; depth.Volume = 30;
        lp.OnMarketDepth(depth);
        Check(lp.askRows[0].Size == 0 && lp.askRows[1].Price == 102.25 && lp.askRows[1].Size == 30,
            "A later positional update must target the original row");
        depth.Position = 0; depth.Price = 101; depth.Volume = 25;
        lp.OnMarketDepth(depth);
        Check(!lp.askRows[0].Invalidated && lp.askRows[0].CrossedSince == DateTime.MinValue,
            "A replacement price must recover a quarantined slot");

        foreach (bool crossedQuotes in new[] { false, true })
        {
            lp = new LiquidityPulse();
            lp.lastBid = crossedQuotes ? 102 : 100; lp.lastAsk = 100.25; lp.lastTradePrice = 100;
            lp.askRows.Add(new DepthRow { Price = 97, Size = 10, CrossedSince = now });
            lp.Fresh(now);
            lp.SanitizeDepthLocked(now.AddSeconds(3));
            Check(lp.askRows[0].Size == 10 && lp.askRows[0].CrossedSince == DateTime.MinValue,
                "Stale or crossed quotes must not authorize depth invalidation");
        }
        lp = new LiquidityPulse();
        lp.lastBid = 100; lp.lastAsk = 100.25; lp.lastTradePrice = 100; lp.Fresh(now);
        lp.askRows.Add(new DepthRow { Price = 99, Size = 10 });
        lp.SanitizeDepthLocked(now); lp.Fresh(now.AddSeconds(1)); lp.SanitizeDepthLocked(now.AddSeconds(1));
        Check(lp.askRows[0].Size == 10, "Exactly four ticks must remain inside the tolerance");
        lp.askRows[0].Price = 97;
        lp.stale = true;
        lp.SanitizeDepthLocked(now.AddSeconds(1));
        Check(lp.askRows[0].CrossedSince == DateTime.MinValue, "Stale depth must suspend validation");
        lp.stale = false; lp.depthAgeSeconds = 3;
        lp.askRows[0].CrossedSince = now; lp.Fresh(now.AddSeconds(1));
        lp.SanitizeDepthLocked(now.AddSeconds(1));
        Check(lp.askRows[0].Size == 10 && lp.askRows[0].CrossedSince == DateTime.MinValue,
            "Depth older than two seconds must not authorize invalidation");
        lp.askRows.Add(new DepthRow { Price = 98, Size = 0 });
        lp.bidRows.Add(new DepthRow { Price = 96, Size = 0 });
        Check(lp.IsPriceInVisibleWindowLocked(lp.askRows, 98, true)
            && lp.IsPriceInVisibleWindowLocked(lp.askRows, 96.5, true)
            && !lp.IsPriceInVisibleWindowLocked(lp.askRows, 95.5, true),
            "Ordinary zero-size rows remain visible depth levels and opposite edges");

        lp = new LiquidityPulse();
        var zone = new ResidualZone { Resolved = now, PeakSize = 29, QualifyingThreshold = 10 };
        Check(lp.GetPulledZoneFadeFactor(zone, now) == 1, "Ordinary fade starts at full relative opacity");
        Check(lp.GetPulledZoneFadeFactor(zone, now.AddMinutes(7.5)) == 0.5, "Ordinary half-life");
        Check(lp.GetPulledZoneFadeFactor(zone, now.AddMinutes(15)) == 0, "Ordinary expiration boundary");
        zone.PeakSize = 30;
        Check(lp.GetPulledZoneFadeFactor(zone, now.AddMinutes(22.5)) == 0.5, "3x boundary uses large tier");
        zone.PeakSize = 99;
        Check(lp.GetPulledZoneFadeFactor(zone, now.AddMinutes(45)) == 0, "Below 10x still expires");
        zone.PeakSize = 100;
        Check(lp.GetPulledZoneFadeFactor(zone, now.AddMinutes(120)) == 1, "10x tier retains opacity");
        zone.PeakSize = 12; zone.QualifyingThreshold = 9; lp.PulledZoneFadeMinutes = 0;
        Check(lp.GetPulledZoneFadeFactor(zone, now) == 0, "Zero ordinary duration hides immediately");
        zone.PeakSize = 27; lp.LargePulledZoneFadeMinutes = 0;
        Check(lp.GetPulledZoneFadeFactor(zone, now) == 0, "Zero large duration hides immediately");
        Check(lp.GetPulledZoneFadeFactor(zone, now.AddMinutes(-1)) >= 0, "Clock jitter must not create negative opacity");
        lp = new LiquidityPulse();
        var wall = new WallState { Price = 100, IsAsk = true, FirstSeen = now.AddMinutes(-1),
            LastSeenAboveThreshold = now, PeakSize = 100, QualifyingThreshold = 10 };
        lp.AddResidualZoneLocked(wall, now);
        Check(lp.residualZones.Count == 1 && lp.residualZones[0].QualifyingThreshold == 10,
            "Zone must inherit the wall's original qualifying threshold");
        wall.QualifyingThreshold = 20; wall.PeakSize = 120;
        lp.AddResidualZoneLocked(wall, now);
        Check(lp.residualZones.Count == 1 && lp.residualZones[0].QualifyingThreshold == 10
            && lp.residualZones[0].PeakSize == 120, "Live-zone merges preserve the original threshold");
        lp.residualZones[0].State = ResidualZoneState.Gone;
        lp.residualZones[0].Created = now.AddMinutes(-121);
        lp.residualZones[0].Resolved = now;
        lp.residualZones.Add(new ResidualZone { Created = now, Resolved = now.AddMinutes(-15),
            PeakSize = 20, QualifyingThreshold = 10, State = ResidualZoneState.Gone });
        lp.residualZones.Add(new ResidualZone { Created = now, Resolved = now.AddMinutes(-45),
            PeakSize = 30, QualifyingThreshold = 10, State = ResidualZoneState.Gone });
        lp.residualZones.Add(new ResidualZone { Created = now, Resolved = now.AddMinutes(-5),
            PeakSize = 20, QualifyingThreshold = 10, State = ResidualZoneState.Taken });
        lp.PruneEventHistoryLocked(now);
        Check(lp.residualZones.Count == 0, "Prune expires each fade tier and caps exceptional zones by original age");

        foreach (bool isAsk in new[] { false, true })
        {
            double direction = isAsk ? -1 : 1;
            lp = InteractionFixture(now, isAsk);
            lp.ProcessInteractionTradeLocked(now, 100 + direction, 5, 0, false);
            var interaction = lp.interactions[0];
            Check(lp.logs.Contains("INTERACTION_START") && interaction.LastSize == 30,
                "Approach starts with the currently visible size");
            Check(!lp.logs.Contains("INTERACTION_CROSS"), "Starting beyond a level must not invent a crossing");
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(10), 100, 7, isAsk ? 1 : -1, false);
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(20), 100, 7, isAsk ? 1 : -1, false);
            Check(interaction.Tests == 1 && (isAsk ? interaction.BuyVolume : interaction.SellVolume) == 14,
                "Continuous contact is one test; genuine identical prints both count");
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(30), 100, 3, 0, false);
            Check(interaction.NeutralVolume == 3, "Unclassified executions remain explicitly separate");
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(40), 100 - direction * 0.25, 1, 0, false);
            Check(lp.logs.Contains("INTERACTION_CROSS"), "Crossing through either side must be symmetric");
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(50), 100 + direction * 3, 1, 0, false);
            Check(lp.logs.Contains("INTERACTION_LEAVE") && lp.logs.Contains("INTERACTION_RECROSS"),
                "Departure and recross are recorded independently");
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(100), 100 + direction, 1, 0, false);
            Check(lp.logs.Contains("INTERACTION_RETURN") && lp.interactions.Count == 1,
                "Brief departure and return retain the same approach episode");
            Check(lp.logs.Count(k => k == "INTERACTION_SAMPLE") == 1,
                "Samples are throttled without suppressing contact and crossing events");

            var rows = isAsk ? lp.askRows : lp.bidRows;
            rows[0].Size = 10; lp.UpdateInteractionDepthLocked(now.AddMilliseconds(110));
            rows[0].Size = 25; lp.UpdateInteractionDepthLocked(now.AddMilliseconds(120));
            Check(interaction.RemovedSize == 20 && interaction.AddedSize == 15 && interaction.Refills == 1,
                "All observed depth decreases and subsequent increases are accumulated");
            rows.Clear(); lp.UpdateInteractionDepthLocked(now.AddMilliseconds(130));
            Check(!interaction.LastSize.HasValue && interaction.RemovedSize == 20,
                "A level outside visible depth is unknown, not zero or a withdrawal");
            rows.Add(new DepthRow { Price = 100, Size = 50 });
            lp.UpdateInteractionDepthLocked(now.AddMilliseconds(140));
            Check(interaction.AddedSize == 15 && interaction.Refills == 1,
                "Returning visibility must not manufacture replenishment");

            lp.ProcessInteractionTradeLocked(now.AddSeconds(1), 100 + direction * 3, 1, 0, false);
            lp.ProcessInteractionTradeLocked(now.AddSeconds(4), 100 + direction * 3, 1, 0, false);
            Check(!interaction.Observing && lp.logs.Contains("INTERACTION_END"),
                "Three seconds away ends observation but not price outcome tracking");
            lp.ProcessInteractionTradeLocked(now.AddSeconds(5), 100, 1, 0, false);
            Check(lp.interactions.Count == 2 && lp.interactionWatches[isAsk ? "A:100" : "B:100"].Visits == 2,
                "A subsequent approach gets its own ID and visit number");
        }

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        var first = lp.interactions[0];
        for (int seconds = 5; seconds <= 30; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), seconds == 30 ? 102 : 100, 1, 0, false);
        Check(!lp.logs.Contains("INTERACTION_OUTCOME"),
            "Outcome emission is deferred until feed time advances past the cutoff");
        lp.ProcessInteractionTradeLocked(now.AddSeconds(31), 110, 1, 0, false);
        int outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
        Check(outcomeIndex >= 0 && lp.details[outcomeIndex].Contains("horizon_seconds=30")
            && lp.details[outcomeIndex].Contains("mfe_ticks=8.0") && lp.logTimes[outcomeIndex] == now.AddSeconds(30),
            "Exact-boundary print is included in its horizon");
        Check(!lp.details[outcomeIndex].Contains("mfe_ticks=40.0"),
            "Later price progress cannot alter an earlier horizon");
        Check(lp.logs.Count(k => k == "INTERACTION_BARRIER") == 3,
            "Each favorable 8/16/32 tick barrier is emitted once");
        for (int seconds = 36; seconds < 3600; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 110, 1, 0, false);
        lp.ProcessInteractionTradeLocked(now.AddSeconds(3600), 110, 1, 0, false);
        Check(lp.logs.Count(k => k == "INTERACTION_OUTCOME") == 3, "The hourly horizon waits for later feed time");
        lp.UpdateInteractionClockLocked(now.AddSeconds(3601));
        Check(lp.interactions.Count == 0 && lp.logs.Count(k => k == "INTERACTION_OUTCOME") == 4,
            "All four horizons finish once, including the hourly observation");
        Check(first.BuyVolume == 0 && !first.Observing, "Flow recording ends independently of hourly price tracking");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        for (int seconds = 5; seconds < 30; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
        lp.ProcessInteractionTradeLocked(now.AddSeconds(31), 110, 1, 0, false);
        outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
        Check(lp.details[outcomeIndex].Contains("mfe_ticks=0.0")
            && lp.details[outcomeIndex].Contains("observed_price=100 "),
            "First print after a horizon must not leak into its outcome");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        for (int seconds = 5; seconds < 30; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
        lp.UpdateInteractionDepthLocked(now.AddSeconds(29));
        lp.bidRows[0].Size = 50;
        lp.UpdateInteractionDepthLocked(now.AddSeconds(30.1));
        outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
        Check(lp.details[outcomeIndex].Contains("displayed_added=0 ")
            && lp.interactions[0].AddedSize == 20,
            "Post-cutoff depth changes must not leak into earlier horizon features");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        for (int seconds = 5; seconds < 30; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
        lp.UpdateInteractionDepthLocked(now.AddSeconds(29));
        lp.ProcessInteractionTradeLocked(now.AddSeconds(30), 100, 1, 0, false);
        lp.ProcessInteractionTradeLocked(now.AddSeconds(30), 102, 1, 0, false);
        lp.bidRows[0].Size = 45;
        lp.UpdateInteractionDepthLocked(now.AddSeconds(30));
        Check(!lp.logs.Contains("INTERACTION_OUTCOME"), "Callbacks sharing the cutoff time do not finalize it");
        lp.UpdateInteractionClockLocked(now.AddSeconds(30.5));
        outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
        Check(lp.logs.Count(k => k == "INTERACTION_OUTCOME") == 1 && lp.logTimes[outcomeIndex] == now.AddSeconds(30)
            && lp.details[outcomeIndex].Contains("mfe_ticks=8.0") && lp.details[outcomeIndex].Contains("displayed_added=15 "),
            "Every trade and depth callback at the cutoff is included once time advances");

        foreach (bool viaDepth in new[] { false, true })
        {
            lp = InteractionFixture(now, false);
            lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
            var departed = lp.interactions[0];
            lp.UpdateInteractionDepthLocked(now.AddSeconds(0.5));
            lp.ProcessInteractionTradeLocked(now.AddSeconds(1), 103, 1, 0, false);
            lp.bidRows[0].Size = 20;
            lp.UpdateInteractionDepthLocked(now.AddSeconds(2.5));
            Check(departed.Observing && departed.RemovedSize == 10, "Depth is observed within the departure window");
            lp.bidRows[0].Size = 5;
            if (viaDepth) lp.UpdateInteractionDepthLocked(now.AddSeconds(4));
            else lp.UpdateInteractionClockLocked(now.AddSeconds(4));
            Check(!departed.Observing && departed.RemovedSize == 10
                && lp.details.Any(d => d.Contains("reason=departed")),
                "Departures expire on " + (viaDepth ? "depth" : "clock") + " updates before consuming more flow");
            lp.ProcessInteractionTradeLocked(now.AddSeconds(5), 100, 4, 0, false);
            Check(!lp.logs.Contains("INTERACTION_RETURN") && departed.NeutralVolume == 1
                && lp.interactionWatches["B:100"].Visits == 2 && lp.interactions.Count == 2,
                "Returning after an expired departure is a new visit");
        }
        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        var away = lp.interactions[0];
        lp.UpdateInteractionDepthLocked(now.AddSeconds(1));
        lp.ProcessInteractionTradeLocked(now.AddSeconds(1), 103, 1, 0, false);
        lp.UpdateInteractionDepthLocked(now.AddSeconds(2.5));
        lp.UpdateInteractionDepthLocked(now.AddSeconds(4.5));
        lp.ProcessInteractionTradeLocked(now.AddSeconds(5), 100, 4, 0, false);
        Check(!away.Observing && away.NeutralVolume == 1 && !lp.logs.Contains("INTERACTION_RETURN")
            && lp.interactionWatches["B:100"].Visits == 2,
            "A return trade after three seconds away cannot resume the old interaction");

        foreach (string issue in new[] { "gap", "rewind", "close", "termination" })
        {
            lp = InteractionFixture(now, false);
            lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
            if (issue == "gap") lp.UpdateInteractionClockLocked(now.AddSeconds(11));
            if (issue == "rewind") { lp.lastClockTime = now; lp.AdvanceClockLocked(now.AddSeconds(-3)); }
            if (issue == "close") { lp.phase = SessionPhase.PostClose; lp.UpdateInteractionClockLocked(now); }
            if (issue == "termination") { lp.State = State.Terminated; lp.InterruptInteractionsForTerminationLocked(now); }
            Check(lp.interactions.Count == 0 && lp.logs.Contains("INTERACTION_INTERRUPTED")
                && !lp.logs.Contains("INTERACTION_OUTCOME"), "Unreliable observations are censored: " + issue);
        }

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.State = State.Terminated;
        lp.LogSessionLocked(now, "SNAPSHOT", "", double.NaN, 0, "");
        lp.InterruptInteractionsForTerminationLocked(now);
        Check(!lp.logs.Contains("SNAPSHOT") && lp.logs.Contains("INTERACTION_INTERRUPTED")
            && lp.details.Any(d => d.Contains("reason=indicator_terminated")) && lp.interactions.Count == 0,
            "Termination queues only its interruption rows before pending interactions are cleared");
        Check(!lp.SessionLogAcceptsLocked(), "Terminated logging closes after the interruption rows");
        lp.State = State.Historical; lp.loggingTerminationInterruptions = true;
        Check(!lp.SessionLogAcceptsLocked(), "Historical rows remain excluded");

        lp = InteractionFixture(now, false);
        lp.EnableSessionLog = false;
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.EnableSessionLog = true; lp.EnableInteractionLog = false;
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.EnableInteractionLog = true; lp.State = State.Historical;
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.State = State.Realtime; lp.sessionLogFailed = true;
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        Check(lp.logs.Count == 0 && lp.interactions.Count == 0,
            "Disabled, historical and failed logging must not collect interaction state");

        lp = InteractionFixture(now, false);
        for (int i = 0; i < InteractionPendingLimit; i++)
        {
            var watch = new InteractionWatch { Id = "capacity" + i, Price = 100, Available = true };
            lp.interactions.Add(new LevelInteraction { Watch = watch, Id = "old" + i,
                Started = now, LastTrade = now, StartPrice = 100, LastPrice = 100, Observing = false });
        }
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        Check(lp.interactions.Count == InteractionPendingLimit && lp.details.Any(d => d.Contains("reason=capacity")),
            "Capacity limits explicitly interrupt the oldest outcome instead of silently dropping it");

        lp = InteractionFixture(now, false);
        lp.interactionWatches.Clear();
        lp.bidWalls[100] = new WallState { Price = 100, FirstSeen = now.AddSeconds(-3),
            PeakSize = 30, QualifyingThreshold = 10, Active = true };
        lp.askWalls[101] = new WallState { Price = 101, FirstSeen = now.AddSeconds(-2),
            PeakSize = 30, QualifyingThreshold = 10, Active = true };
        lp.residualZones.Add(new ResidualZone { Price = 100, Created = now.AddMinutes(-1),
            PeakSize = 50, QualifyingThreshold = 12, State = ResidualZoneState.Gone });
        lp.DiscoverInteractionLevelsLocked(now);
        Check(lp.interactionWatches.Count == 1 && lp.interactionWatches["B:100"].Source == "WALL",
            "Discovery respects minimum wall age and coalesces a wall and zone at the same side/price");
        lp.bidWalls.Clear();
        lp.DiscoverInteractionLevelsLocked(now);
        Check(lp.interactionWatches["B:100"].Source == "GONE",
            "Pulled historical areas remain eligible while they remain in retained zones");
        lp.residualZones.Clear(); lp.DiscoverInteractionLevelsLocked(now);
        Check(lp.interactionWatches.Count == 0, "Expired sources do not retain idle watches");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.UpdateInteractionDepthLocked(now);
        lp.UpdateInteractionDepthLocked(now.AddSeconds(3));
        Check(lp.interactions.Count == 1 && lp.details.Any(d => d.Contains("status=depth_gap"))
            && lp.interactions[0].BookGaps == 1,
            "A returning depth update flags the gap without discarding continuous tape");
        lp.ProcessInteractionTradeLocked(now.AddSeconds(4), 100, 1, 0, false);
        Check(lp.interactions.Count == 1 && lp.interactionSequence == 1,
            "Book recovery preserves the interaction ID");

        foreach (bool isAsk in new[] { false, true })
        {
            lp = InteractionFixture(now, isAsk);
            lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
            var interaction = lp.interactions[0];
            var rows = isAsk ? lp.askRows : lp.bidRows;
            lp.lastAsk = lp.lastBid;
            lp.UpdateInteractionClockLocked(now.AddMilliseconds(10));
            rows[0].Size = 2;
            lp.UpdateInteractionDepthLocked(now.AddMilliseconds(20));
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(30), 100, 9, 1, true);
            Check(interaction.InvalidQuoteVolume == 9 && interaction.BuyVolume == 0
                && interaction.NeutralVolume == 1 && interaction.LastTrade == now.AddMilliseconds(30),
                "Invalid own quotes preserve price but cannot manufacture classified or neutral flow");
            Check(!interaction.LastSize.HasValue && interaction.RemovedSize == 0 && interaction.BookGaps == 0,
                "Brief stored quote crossings suspend depth without creating a sustained quality gap");
            lp.lastAsk = 100.25; rows[0].Size = 60;
            lp.UpdateInteractionDepthLocked(now.AddMilliseconds(62));
            Check(interaction.LastSize == 60 && interaction.AddedSize == 0 && interaction.Refills == 0,
                "Recovery re-baselines size without inventing a refill across unknown depth");
            rows[0].Size = 40; lp.UpdateInteractionDepthLocked(now.AddMilliseconds(70));
            rows[0].Size = 50; lp.UpdateInteractionDepthLocked(now.AddMilliseconds(80));
            Check(interaction.RemovedSize == 20 && interaction.AddedSize == 10 && interaction.Refills == 1,
                "Healthy post-recovery depth is accumulated normally");
            Check(!lp.details.Any(d => d.Contains("status=quotes_invalid"))
                && interaction.QuoteFlickers == 1 && lp.interactionQuoteFlickersSuppressed == 1
                && !lp.logs.Contains("INTERACTION_INTERRUPTED"),
                "Sub-100ms quote crossings are counted, but not emitted as quality gaps");
            for (int seconds = 5; seconds <= 35; seconds += 5)
                lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
            int qualityOutcome = lp.logs.IndexOf("INTERACTION_OUTCOME");
            Check(qualityOutcome >= 0 && lp.details[qualityOutcome].Contains("flow_complete=0")
                && lp.details[qualityOutcome].Contains("schema=3"),
                "Price outcomes retain explicit incomplete-flow provenance");
        }

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.RegisterInteractionLevelLocked(101, true, now.AddMinutes(-1), 30, 10, "WALL");
        lp.ProcessInteractionTradeLocked(now.AddMilliseconds(10), 100, 1, 0, false);
        var affected = lp.interactions[0];
        var unaffected = lp.interactions[1];
        lp.EndInteractionBookObservationsLocked(now.AddSeconds(1), "depth_invalidated", 100, false);
        Check(!affected.Observing && unaffected.Observing && lp.interactions.Count == 2
            && affected.BookGaps == 1 && unaffected.BookGaps == 0,
            "Local quarantine ends only the matching side/price book observation, not other levels or price outcomes");
        lp.ResetBookLocked();
        Check(lp.interactions.Count == 2 && !unaffected.Observing && lp.interactionWatches.Count == 0
            && lp.lastInteractionTrade != DateTime.MinValue,
            "Book reset ends local observations and clears discovery without discarding continuous price tracking");
        for (int seconds = 5; seconds <= 35; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 102, 1, 0, false);
        Check(lp.logs.Count(k => k == "INTERACTION_OUTCOME") == 2
            && !lp.logs.Contains("INTERACTION_INTERRUPTED"),
            "Book-reset price outcomes continue with their original IDs");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.depthAgeSeconds = 3;
        lp.UpdateInteractionClockLocked(now.AddSeconds(1));
        lp.ProcessInteractionTradeLocked(now.AddSeconds(2), 102, 1, 0, false);
        Check(lp.interactions.Count == 1 && lp.interactions[0].LastPrice == 102
            && lp.interactions[0].BookIssue == "depth_stale",
            "Stale depth does not erase fresh trade prices");
        lp.ProcessInteractionTradeLocked(now.AddSeconds(13), 110, 1, 0, false);
        Check(lp.interactions.Count == 0 && lp.details.Any(d => d.Contains("reason=trade_gap")),
            "Actual trade gaps still censor price outcomes even during book uncertainty");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.lastClockTime = now; lp.crossClose = true;
        lp.AdvanceClockLocked(now.AddSeconds(1));
        Check(lp.interactions.Count == 0 && lp.details.Any(d => d.Contains("reason=session_closed")),
            "Session-close book resets must still censor all pending price outcomes");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        for (int seconds = 1; seconds <= 3601; seconds++)
        {
            DateTime time = now.AddSeconds(seconds);
            if (seconds % 14 == 0)
            {
                lp.lastAsk = lp.lastBid;
                lp.UpdateInteractionClockLocked(time);
                lp.ProcessInteractionTradeLocked(time, 100, 1, 0, false);
                lp.lastAsk = 100.25;
                lp.UpdateInteractionDepthLocked(time.AddMilliseconds(62));
            }
            else
            {
                lp.ProcessInteractionTradeLocked(time, 100, 1, 0, false);
                lp.UpdateInteractionDepthLocked(time);
            }
        }
        Check(lp.interactions.Count == 0 && lp.logs.Count(k => k == "INTERACTION_OUTCOME") == 4
            && !lp.logs.Contains("INTERACTION_INTERRUPTED")
            && lp.interactionQuoteFlickersSuppressed > 100
            && lp.interactions.Count == 0 && lp.details.Any(d => d.Contains("flow_complete=1")
                && d.Contains("quote_flickers=")),
            "Repeated 62ms crossings are counted without erasing clean continuous-tape outcomes");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.lastAsk = lp.lastBid;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(10));
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(110));
        Check(lp.interactions[0].BookGaps == 1 && lp.details.Any(d => d.Contains("status=quotes_invalid"))
            && lp.interactionQuoteFlickersSuppressed == 0,
            "Stored quote invalidity persisting for 100ms is retained as a genuine book-quality gap");
        lp.lastAsk = 100.25;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(125));
        Check(lp.interactions[0].BookGaps == 1 && lp.logs.Count(k => k == "INTERACTION_QUALITY") == 2,
            "Sustained quote quality recovers once without being relabeled as a flicker");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.lastAsk = lp.lastBid;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(10));
        lp.lastAsk = 100.25;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(125));
        Check(lp.interactions[0].BookGaps == 1 && lp.interactions[0].QuoteFlickers == 0
            && lp.details.Any(d => d.Contains("status=quotes_invalid"))
            && lp.details.Any(d => d.Contains("status=recovered")),
            "Sustained quote invalidity first checked at recovery is still recorded as a gap");
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(130));
        Check(lp.interactions[0].BookGaps == 1 && lp.logs.Count(k => k == "INTERACTION_QUALITY") == 2,
            "A sustained episode recorded at recovery is not counted twice");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        Func<int, double, MarketDataEventArgs> bidAt = (ms, bid) => new MarketDataEventArgs
            { Time = now.AddMilliseconds(ms), MarketDataType = MarketDataType.Bid, Price = bid };
        lp.OnMarketData(bidAt(0, 100.25));
        lp.UpdateInteractionClockLocked(now); // detection pass; 40/80ms callbacks fall inside the 150ms throttle
        lp.OnMarketData(bidAt(40, 100));
        lp.OnMarketData(bidAt(80, 100.25));
        lp.OnMarketData(new MarketDataEventArgs { Time = now.AddMilliseconds(110),
            MarketDataType = MarketDataType.Last, Price = 100, Bid = 100, Ask = 100.25, Volume = 1 });
        Check(lp.interactions[0].BookGaps == 0 && lp.interactions[0].QuoteFlickers == 1
            && !lp.details.Any(d => d.Contains("status=quotes_invalid")),
            "Separate sub-100ms bid/ask callback flickers are not merged into one sustained gap");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.lastAsk = lp.lastBid;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(10));
        lp.EndInteractionObservationLocked(now.AddMilliseconds(50), lp.interactions[0], "departed");
        lp.lastAsk = 100.25;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(60));
        Check(lp.interactions[0].QuoteFlickers == 1 && lp.interactions[0].BookGaps == 0,
            "A brief quote flicker overlapping a closed observation is retained as a flicker");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.lastAsk = lp.lastBid;
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(10));
        lp.EndInteractionObservationLocked(now.AddMilliseconds(50), lp.interactions[0], "departed");
        lp.UpdateInteractionClockLocked(now.AddMilliseconds(110));
        Check(lp.interactions[0].BookGaps == 1 && lp.details.Any(d => d.Contains("status=quotes_invalid")),
            "A sustained quote issue starting during observation remains quality-flagged after END");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.lastAsk = lp.lastBid;
        lp.ProcessInteractionTradeLocked(now.AddSeconds(1), 100, 8, 1, false);
        Check(lp.interactions[0].BuyVolume == 8 && lp.interactions[0].InvalidQuoteVolume == 0,
            "Valid trade-owned quotes may classify flow despite asynchronous invalid cached quotes");

        foreach (double invalidPrice in new[] { double.NaN, double.PositiveInfinity, 0.0, -1.0 })
        {
            lp = InteractionFixture(now, false);
            lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
            lp.ProcessInteractionTradeLocked(now.AddSeconds(1), invalidPrice, 1, 0, false);
            Check(lp.interactions.Count == 0 && lp.details.Any(d => d.Contains("reason=trade_price_invalid")),
                "Nonfinite or nonpositive prices cannot produce plausible-looking outcomes");
        }

        lp = InteractionFixture(now, false);
        lp.bidRows[0].Invalidated = true;
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        Check(lp.interactions.Count == 0, "Quarantined exact-price rows cannot immediately start another observation");
        lp.bidRows[0].Invalidated = false;
        lp.ProcessInteractionTradeLocked(now.AddSeconds(1), 100, 1, 0, false);
        Check(lp.interactions.Count == 1, "A healthy later row update permits a new observation");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        for (int seconds = 5; seconds <= 30; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
        lp.lastAsk = lp.lastBid;
        lp.UpdateInteractionClockLocked(now.AddSeconds(30.1));
        outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
        Check(lp.details[outcomeIndex].Contains("flow_complete=1")
            && lp.interactions[0].BookGaps == 0,
            "Book uncertainty detected after a cutoff must not be retroactively injected into that horizon");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        for (int seconds = 5; seconds <= 30; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
        lp.EndInteractionBookObservationsLocked(now.AddSeconds(30.1), "depth_invalidated", 100, false);
        outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
        Check(lp.details[outcomeIndex].Contains("flow_complete=1") && lp.interactions[0].BookGaps == 1,
            "Late quarantine cannot change an earlier horizon before the clock path runs");

        foreach (bool viaDepth in new[] { false, true })
        {
            lp = InteractionFixture(now, false);
            lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
            var bounded = lp.interactions[0];
            for (int seconds = 5; seconds <= 120; seconds += 5)
                lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
            lp.ProcessInteractionTradeLocked(now.AddSeconds(120), 100, 4, 0, false);
            Check(bounded.NeutralVolume == 29 && bounded.Observing,
                "All primary prints sharing the 120-second observation boundary are included");
            lp.lastAsk = lp.lastBid;
            if (viaDepth) lp.UpdateInteractionDepthLocked(now.AddSeconds(120.1));
            else lp.UpdateInteractionClockLocked(now.AddSeconds(120.1));
            Check(!bounded.Observing && bounded.BookGaps == 0,
                "Quality issues after observation expiry cannot contaminate frozen local flow");
        }

        foreach (bool lockViaBid in new[] { false, true })
        {
            lp = InteractionFixture(now, false);
            lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
            var locked = lp.interactions[0];
            var bidDepth = new MarketDepthEventArgs { Time = now.AddMilliseconds(10),
                MarketDataType = MarketDataType.Bid, Operation = Operation.Update, Position = 0,
                Price = 100, Volume = 10 };
            lp.OnMarketDepth(bidDepth);
            lp.OnMarketData(new MarketDataEventArgs { Time = now.AddMilliseconds(20),
                MarketDataType = lockViaBid ? MarketDataType.Bid : MarketDataType.Ask,
                Price = lockViaBid ? 100.25 : 100 });
            lp.OnMarketData(new MarketDataEventArgs { Time = now.AddMilliseconds(82),
                MarketDataType = lockViaBid ? MarketDataType.Bid : MarketDataType.Ask,
                Price = lockViaBid ? 100 : 100.25 });
            bidDepth.Time = now.AddMilliseconds(90); bidDepth.Volume = 50;
            lp.OnMarketDepth(bidDepth);
            Check(locked.BookGaps == 0 && locked.QuoteFlickers == 1
                && locked.AddedSize == 0 && locked.Refills == 0 && locked.LastSize == 50,
                "Primary " + (lockViaBid ? "Bid" : "Ask") + " callbacks must record brief locks between depth updates");
            for (int seconds = 5; seconds <= 35; seconds += 5)
                lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 100, 1, 0, false);
            outcomeIndex = lp.logs.IndexOf("INTERACTION_OUTCOME");
            Check(outcomeIndex >= 0 && lp.details[outcomeIndex].Contains("flow_complete=1")
                && lp.details[outcomeIndex].Contains("quote_flickers=1"),
                "A sub-100ms quote lock seen only by quote callbacks is counted without invalidating the horizon");
        }

        lp = InteractionFixture(now, false);
        lp.LogSnapshotLocked(now, true);
        Check(lp.details.Last().Contains("interactions_pending=0 ")
            && lp.details.Last().Contains("interactions_pending_peak=0 ")
            && lp.details.Last().Contains("interactions_pending_limit=1024 ")
            && lp.details.Last().Contains("interaction_capacity_interruptions=0"),
            "Snapshots identify the new capacity even before any interactions start");
        for (int visit = 0; visit < 600; visit++)
        {
            DateTime approach = now.AddSeconds(visit * 5);
            lp.ProcessInteractionTradeLocked(approach, 100, 1, 0, false);
            lp.ProcessInteractionTradeLocked(approach.AddSeconds(1), 103, 1, 0, false);
            lp.UpdateInteractionClockLocked(approach.AddSeconds(4));
        }
        Check(lp.interactions.Count == 600 && lp.interactionPendingPeak == 600
            && lp.interactionCapacityInterruptions == 0
            && !lp.details.Any(d => d.Contains("reason=capacity")),
            "Six hundred rearmed approaches within an hour retain all pending outcomes without eviction");
        lp.interactionWatches["B:100"].Available = false;
        for (int seconds = 3000; seconds <= 6600; seconds += 5)
            lp.ProcessInteractionTradeLocked(now.AddSeconds(seconds), 103, 1, 0, false);
        Check(lp.interactions.Count == 0
            && lp.details.Count(d => d.Contains("horizon_seconds=3600")) == 600
            && lp.logs.Count(k => k == "INTERACTION_OUTCOME") == 2400,
            "Every retained approach completes all four horizons on a continuous tape");
        lp.LogSnapshotLocked(now.AddSeconds(6600), true);
        Check(lp.details.Last().Contains("interactions_pending=0 ")
            && lp.details.Last().Contains("interactions_pending_peak=600 ")
            && lp.details.Last().Contains("interaction_capacity_interruptions=0"),
            "Peak pending count persists after all outcomes complete");

        lp = InteractionFixture(now, false);
        LevelInteraction evicted = null;
        for (int visit = 0; visit <= InteractionPendingLimit; visit++)
        {
            lp.interactionWatches["B:100"].Armed = true;
            lp.ProcessInteractionTradeLocked(now.AddMilliseconds(visit), 100, 1, 0, false);
            var latest = lp.interactions.Last();
            if (visit == 0) evicted = latest;
            lp.EndInteractionObservationLocked(now.AddMilliseconds(visit), latest, "departed");
        }
        Check(lp.interactions.Count == InteractionPendingLimit && !lp.interactions.Contains(evicted)
            && lp.interactionPendingPeak == InteractionPendingLimit
            && lp.interactionCapacityInterruptions == 1
            && lp.details.Count(d => d.Contains("reason=capacity")) == 1,
            "The hard cap remains bounded and explicitly censors only the oldest pending interaction");
        lp.LogSnapshotLocked(now.AddSeconds(2), true);
        Check(lp.details.Last().Contains("interactions_pending=1024 ")
            && lp.details.Last().Contains("interactions_pending_peak=1024 ")
            && lp.details.Last().Contains("interaction_capacity_interruptions=1"),
            "Snapshots expose pending pressure and cumulative capacity losses");
        lp.InterruptInteractionsLocked(now.AddSeconds(3), "trade_gap");
        lp.LogSnapshotLocked(now.AddSeconds(7), true);
        Check(lp.details.Last().Contains("interactions_pending=0 ")
            && lp.details.Last().Contains("interactions_pending_peak=1024 ")
            && lp.details.Last().Contains("interaction_capacity_interruptions=1"),
            "Feed interruptions clear pending records without erasing instance capacity diagnostics");

        lp = InteractionFixture(now, false);
        lp.ProcessInteractionTradeLocked(now, 100, 1, 0, false);
        lp.BarsInProgress = 1;
        lp.OnMarketData(new MarketDataEventArgs { Time = now, MarketDataType = MarketDataType.Last,
            Price = 100, Bid = 99.75, Ask = 100, Volume = 25 });
        Check(lp.interactions[0].BuyVolume == 0 && lp.interactionSequence == 1,
            "Secondary callbacks cannot add interaction trades or new episodes");

        // Session VWAP follows the ETH session overnight and an RTH-only anchor from 9:30 to 16:00 ET.
        NinjaTrader.Core.Globals.GeneralOptions = new NinjaTrader.Core.GeneralOptionsStub { TimeZoneInfo = EasternTz };
        lp = new LiquidityPulse { sessionVwapModeSeries = new Series<int>() };
        DateTime day = new DateTime(2026, 12, 15);
        lp.PrimaryTick(day.AddHours(18).AddMinutes(1), 100, 10, true, true);
        lp.PrimaryTick(day.AddDays(1).AddHours(9).AddMinutes(30), 100, 10, true, false);
        Check(lp.sessionVwapModeSeries[0] == 0 && lp.sessionVwapSeries[0] == 100,
            "The bar closing at 9:30 ET still belongs to the ETH session VWAP");
        lp.PrimaryTick(day.AddDays(1).AddHours(9).AddMinutes(31), 200, 5, true, false);
        lp.PrimaryTick(day.AddDays(1).AddHours(9).AddMinutes(31), 200, 10, false, false);
        Check(lp.sessionVwapModeSeries[0] == 1 && lp.sessionVwapSeries[0] == 200
            && lp.rthCumVol == 10 && lp.sessionCumVol == 30,
            "RTH VWAP starts at 9:30 without overnight volume or developing-bar double counting");
        lp.PrimaryTick(day.AddDays(1).AddHours(16), 300, 10, true, false);
        Check(lp.sessionVwapModeSeries[0] == 1 && lp.sessionVwapSeries[0] == 250,
            "The bar closing at 16:00 ET is the last RTH VWAP bar");
        lp.PrimaryTick(day.AddDays(1).AddHours(16).AddMinutes(1), 100, 10, true, false);
        Check(lp.sessionVwapModeSeries[0] == 0 && lp.sessionVwapSeries[0] == 160,
            "After 16:00 ET the line returns to the full ETH session VWAP");
        lp.PrimaryTick(day.AddDays(1).AddHours(18).AddMinutes(1), 400, 10, true, true);
        lp.PrimaryTick(day.AddDays(2).AddHours(9).AddMinutes(31), 500, 10, true, false);
        Check(lp.sessionVwapModeSeries[0] == 1 && lp.sessionVwapSeries[0] == 500,
            "Each trading day starts a fresh RTH VWAP");

        NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo = TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time");
        lp = new LiquidityPulse { sessionVwapModeSeries = new Series<int>() };
        lp.PrimaryTick(DateTime.SpecifyKind(day.AddHours(8).AddMinutes(31), DateTimeKind.Utc), 100, 10, true, true);
        Check(lp.sessionVwapModeSeries[0] == 1 && lp.rthAnchorDate == day,
            "Bar timestamps use NinjaTrader's configured Central zone rather than their kind or the PC zone");
        lp.PrimaryTick(day.AddHours(15).AddMinutes(1), 200, 10, true, false);
        Check(lp.sessionVwapModeSeries[0] == 0 && lp.sessionVwapSeries[0] == 150,
            "Central-zone timestamps switch to ETH after 16:00 Eastern");

        NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo = EasternTz;
        lp = new LiquidityPulse { sessionVwapModeSeries = new Series<int>() };
        lp.PrimaryTick(day.AddHours(10), 50, 10, true, true);
        lp.PrimaryTick(day.AddDays(1).AddHours(9).AddMinutes(29).AddSeconds(59), 100, 5, true, false);
        Check(lp.sessionVwapModeSeries[0] == 0, "A developing bar before 9:30 remains ETH");
        lp.PrimaryTick(day.AddDays(1).AddHours(9).AddMinutes(30).AddSeconds(1), 200, 10, false, false);
        Check(lp.sessionVwapModeSeries[0] == 1 && lp.sessionVwapSeries[0] == 200
            && lp.rthAnchorDate == day.AddDays(1) && lp.rthCumVol == 10 && lp.sessionCumVol == 20,
            "A developing bar entering RTH resets the daily anchor and replaces its ETH contribution");
        lp.PrimaryTick(day.AddDays(1).AddHours(15).AddMinutes(59).AddSeconds(59), 300, 5, true, false);
        Check(lp.sessionVwapModeSeries[0] == 1 && lp.rthCumVol == 15,
            "A developing bar before 16:00 contributes to RTH");
        lp.PrimaryTick(day.AddDays(1).AddHours(16).AddSeconds(1), 400, 10, false, false);
        Check(lp.sessionVwapModeSeries[0] == 0 && lp.sessionVwapSeries[0] == 650.0 / 3.0
            && lp.rthCumVol == 10 && lp.rthCumPv == 2000 && lp.sessionCumVol == 30,
            "A developing bar leaving RTH removes its old contribution and uses the ETH VWAP");
        var reloaded = new LiquidityPulse { sessionVwapModeSeries = new Series<int>(), State = State.Historical };
        reloaded.PrimaryTick(day.AddHours(10), 50, 10, true, true);
        reloaded.PrimaryTick(day.AddDays(1).AddHours(9).AddMinutes(30).AddSeconds(1), 200, 10, true, false);
        reloaded.PrimaryTick(day.AddDays(1).AddHours(16).AddSeconds(1), 400, 10, true, false);
        Check(reloaded.sessionVwapSeries[0] == lp.sessionVwapSeries[0]
            && reloaded.rthCumPv == lp.rthCumPv && reloaded.rthCumVol == lp.rthCumVol,
            "Developing-bar boundary crossings agree with reloaded historical bars");
        Console.WriteLine(assertions + " behavioral assertions passed.");
    }
}
""";
var fixtureTree = CSharpSyntaxTree.ParseText(fixture);
var root = fixtureTree.GetCompilationUnitRoot();
var fixtureClass = root.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.Text == "LiquidityPulse");
root = root.ReplaceNode(fixtureClass, fixtureClass.AddMembers(members));
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
    .Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
var compilation = CSharpCompilation.Create("LiquidityPulseBehavior",
    [CSharpSyntaxTree.Create(root)], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var assemblyStream = new MemoryStream();
var result = compilation.Emit(assemblyStream);
if (!result.Success)
    throw new Exception(string.Join(Environment.NewLine, result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
var assembly = Assembly.Load(assemblyStream.ToArray());
assembly.GetType("LiquidityPulse")!.GetMethod("Run")!.Invoke(null, null);
Console.WriteLine("Complete indicator parses as C# 5. NT8/SharpDX compilation still requires NinjaTrader.");
