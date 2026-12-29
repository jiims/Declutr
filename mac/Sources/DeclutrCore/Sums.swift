import Foundation

public enum Period: Int, CaseIterable, Sendable { case week, month, year, all }

/// One column of a chart: a day, a month, a year or an hour.
public struct Slot: Sendable { public let from: Date, short: String, full: String; public var t = Tally() }

/// The sums behind the Stats page.
public struct Sums: Sendable {
    public private(set) var slots: [Slot] = [], hours: [Slot] = [], all = Tally()
    /// Photos, screenshots, videos, documents.
    public private(set) var kinds = [Tally](repeating: Tally(), count: 4)
    public private(set) var folders: [(String, Int64)] = [], biggest: [(String, Int64)] = []
    public private(set) var activeDays = 0, longestRun = 0, bestCount = 0, bestDay = Date()

    public init(_ events: [Event], _ p: Period, today now: Date = Date()) {
        let cal = Media.calendar, today = cal.startOfDay(for: now), first = events.map(\.when).min().map { cal.startOfDay(for: $0) } ?? today
        func add(_ c: Calendar.Component, _ n: Int, _ d: Date) -> Date { cal.date(byAdding: c, value: n, to: d)! }
        func start(_ c: Calendar.Component, _ d: Date) -> Date { cal.dateInterval(of: c, for: d)!.start }
        var from: Date, step = Calendar.Component.day
        switch p {
        case .week: from = add(.day, -6, today)
        case .month: from = add(.day, -29, today)
        case .year: from = add(.month, -11, start(.month, today)); step = .month
        case .all:
            let days = cal.dateComponents([.day], from: first, to: today).day ?? 0; from = days < 14 ? add(.day, -13, today) : first
            if days > 1100 { step = .year; from = start(.year, first) } else if days > 45 { step = .month; from = start(.month, first) }
        }
        var d = from; while d <= today { slots.append(Slot(from: d, short: Say.date(d, step == .day ? "d MMM" : step == .month ? "MMM" : "yyyy"), full: Say.date(d, step == .day ? "EEE d MMM yyyy" : step == .month ? "MMMM yyyy" : "yyyy"))); d = add(step, 1, d) }
        func clock(_ h: Int) -> String { DateFormatter.localizedString(from: cal.date(from: DateComponents(year: 2001, month: 1, day: 1, hour: h % 24))!, dateStyle: .none, timeStyle: .short) }
        for h in 0..<24 { hours.append(Slot(from: today, short: clock(h), full: clock(h) + " to " + clock(h + 1))) }
        let by = Dictionary(uniqueKeysWithValues: slots.enumerated().map { ($1.from, $0) }); var place: [String: Int64] = [:], swiped: [Date: Int] = [:], files: [(String, Int64)] = []
        for e in events where e.when >= from {
            if let n = by[start(step, e.when)] { slots[n].t.count(e.status, e.size) }
            all.count(e.status, e.size); let k = Media.kind(of: e.path) ?? .photo; kinds[k == .document ? 3 : k == .video ? 2 : Media.isScreenshot(e.path) ? 1 : 0].count(e.status, e.size)
            if e.status == .gone || e.status == .shrunk { place[(e.path as NSString).deletingLastPathComponent, default: 0] += e.size; if e.status == .gone { files.append((e.path, e.size)) } }
            if e.status.isSwipe { hours[cal.component(.hour, from: e.when)].t.count(e.status, e.size); swiped[cal.startOfDay(for: e.when), default: 0] += 1 }
        }
        func top(_ l: [(String, Int64)]) -> [(String, Int64)] { Array(l.sorted { $0.1 != $1.1 ? $0.1 > $1.1 : $0.0 < $1.0 }.prefix(6)) }
        folders = top(place.map { ($0.key, $0.value) }); biggest = top(files); activeDays = swiped.count; var run = 0, before = Date.distantPast
        for (d, n) in swiped.sorted(by: { $0.key < $1.key }) { run = before != .distantPast && add(.day, 1, before) == d ? run + 1 : 1; before = d; longestRun = max(longestRun, run); if n > bestCount { bestCount = n; bestDay = d } }
    }

    /// One line a day for a spreadsheet. No file or folder names.
    public static func csv(_ events: [Event]) -> String {
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.calendar = Media.calendar; f.dateFormat = "yyyy-MM-dd"
        return "Date,Swiped,Binned,Binned bytes,Kept,Saved for later,Cleared files,Cleared bytes,Moved to a folder,Videos shrunk\r\n" + Dictionary(grouping: events) { Media.calendar.startOfDay(for: $0.when) }.sorted { $0.key < $1.key }.map { d, l in
            var t = Tally(); for e in l { t.count(e.status, e.size) }; return ([f.string(from: d)] + [t.swipes, t.binned, Int(t.binnedBytes), t.kept, t.later, t.cleared, Int(t.clearedBytes), t.filed, t.shrunk].map(String.init)).joined(separator: ",") + "\r\n"
        }.joined()
    }

    /// A round number for the gridlines, three or four of which reach past the tallest column.
    public static func step(_ most: Double, bytes: Bool) -> Double {
        var unit = 1.0; if bytes { while most / unit >= 1000 { unit *= 1000 } }; let v = max(most / unit, bytes ? 0.001 : 1) / 4, ten = pow(10, floor(log10(v)))
        let s = ([1, 2, 2.5, 5, 10].first { $0 * ten >= v } ?? 10) * ten; return bytes ? s * unit : max(1, s.rounded(.up))
    }
}
