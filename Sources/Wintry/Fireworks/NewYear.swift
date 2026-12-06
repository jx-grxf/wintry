import Foundation

enum NewYear {
    /// `WINTRY_NEW_YEAR_IN=30` moves midnight to 30 seconds after launch, to try
    /// the countdown and the show without changing the clock.
    static let debugMidnight: Date? = ProcessInfo.processInfo.environment["WINTRY_NEW_YEAR_IN"]
        .flatMap(Double.init)
        .map { Date().addingTimeInterval($0) }

    static func nextMidnight(after now: Date = .now, calendar: Calendar = .current) -> Date {
        if let debugMidnight, debugMidnight > now { return debugMidnight }
        let year = calendar.component(.year, from: now)
        return calendar.date(from: DateComponents(year: year + 1, month: 1, day: 1)) ?? now
    }

    /// The countdown runs through the last day of the year.
    static func countdownTarget(now: Date = .now, calendar: Calendar = .current) -> Date? {
        let midnight = nextMidnight(after: now, calendar: calendar)
        return midnight.timeIntervalSince(now) <= 86_400 ? midnight : nil
    }

    /// New Year's Day, or the hour after a debug midnight.
    static func isCelebrating(now: Date = .now, calendar: Calendar = .current) -> Bool {
        if let debugMidnight, now >= debugMidnight, now.timeIntervalSince(debugMidnight) < 3_600 { return true }
        let c = calendar.dateComponents([.month, .day], from: now)
        return c.month == 1 && c.day == 1
    }

    static func year(of date: Date, calendar: Calendar = .current) -> Int {
        calendar.component(.year, from: date)
    }
}
