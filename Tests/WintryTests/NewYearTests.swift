import Foundation
import Testing
@testable import Wintry

struct NewYearTests {
    private var calendar: Calendar {
        var c = Calendar(identifier: .gregorian)
        c.timeZone = TimeZone(identifier: "Europe/Vienna")!
        return c
    }

    private func date(_ y: Int, _ m: Int, _ d: Int, _ h: Int = 0, _ min: Int = 0) -> Date {
        calendar.date(from: DateComponents(year: y, month: m, day: d, hour: h, minute: min))!
    }

    @Test func midnightIsTheNextFirstOfJanuary() {
        #expect(NewYear.nextMidnight(after: date(2026, 12, 5), calendar: calendar) == date(2027, 1, 1))
        #expect(NewYear.nextMidnight(after: date(2027, 1, 1, 0, 5), calendar: calendar) == date(2028, 1, 1))
    }

    @Test func countdownOnlyOnNewYearsEve() {
        #expect(NewYear.countdownTarget(now: date(2026, 12, 30, 23, 59), calendar: calendar) == nil)
        #expect(NewYear.countdownTarget(now: date(2026, 12, 31, 8), calendar: calendar) == date(2027, 1, 1))
    }

    @Test func celebratesOnNewYearsDay() {
        #expect(NewYear.isCelebrating(now: date(2027, 1, 1, 14), calendar: calendar))
        #expect(!NewYear.isCelebrating(now: date(2027, 1, 2), calendar: calendar))
    }

    @Test func oldSettingsDecodeWithNewYearDefaults() throws {
        let old = #"{"snow":{"enabled":false},"powerSaving":"never"}"#.data(using: .utf8)!
        let settings = try JSONDecoder().decode(WintrySettings.self, from: old)
        #expect(settings.snow.enabled == false)
        #expect(settings.newYear == NewYearSettings())
    }
}
