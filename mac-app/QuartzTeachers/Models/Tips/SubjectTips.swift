import Foundation

/// Which tip suits a course, and whether its place is ready (#1194):
/// `contracts/shared-rules.json` → `tips.subjectTips`, `whichCourse` and
/// `place`. When one then comes is `TipRules`'.
///
/// By the whole course code and nothing else (235.1). The course's name is
/// never asked, and neither are a code's first letters by themselves: BAND
/// begins like a business course and CHEM like a history course, and a tip
/// for the wrong subject is worse than none.
enum SubjectTips {

    // MARK: - Types

    /// What is selected in a window.
    nonisolated enum Selection: Equatable {
        case section
        /// The course itself, its settings shown.
        case courseSettings
        /// The course itself, its Planning tab shown.
        case coursePlanning
    }

    /// `place.given`: one window, as far as a subject tip's place goes.
    nonisolated struct Window: Equatable {

        // MARK: - Stored properties

        var courseCode: String
        var classPageScheme: ClassPageScheme
        var isKeptForReference: Bool
        /// The course's Language and region.
        var locale: String
        var selected: Selection
        /// Whether Open in Obsidian can be used.
        var obsidianIsInstalled: Bool
    }

    // MARK: - Stored properties

    /// `whichCourse.ontario`: the first three letters of a code that is in
    /// Ontario's list.
    static let ontarioBeginnings: [PlantoirTip: [String]] = [
        .showAStatisticalPlot: ["MDM"],
        .addAGeoGebraSketch: [
            "MAP", "MBF", "MCF", "MCR", "MCT", "MCV", "MEL", "MFM", "MHF", "MPM", "MTH",
        ],
        .writeChemicalFormulas: ["SCH"],
        .addAScienceSimulation: ["SBI", "SES", "SNC", "SPH", "SVN"],
        .letStudentsRunAProgram: ["ICD", "ICS"],
        .letStudentsChangeACircuit: ["TEI", "TEJ", "TEL", "TER"],
        .showA3DModel: [
            "TDA", "TDJ", "TDM", "TDP", "TDR", "TDV", "TMC", "TMI", "TMJ", "TMM", "TMO", "TMP",
            "TMR", "TMS", "TMT", "TMW", "TMY", "ZTP",
        ],
        .writeMusicStudentsCanHear: [
            "AMB", "AMC", "AMD", "AME", "AMG", "AMH", "AMI", "AMJ", "AMK", "AMM", "AMO", "AMP",
            "AMQ", "AMR", "AMS", "AMT", "AMU", "AMV", "AMW", "AMX",
        ],
        .putAVideoOnAPage: [
            "ADA", "ADB", "ADC", "ADD", "ADF", "ADG", "ADP", "ADT", "ADV", "ASM", "ATB", "ATC",
            "ATD", "ATE", "ATF", "ATG", "ATH", "ATI", "ATJ", "ATK", "ATL", "ATM", "ATN", "ATO",
            "ATP", "ATR", "ATS", "ATT", "ATU", "ATW", "ATX", "ATZ", "PAD", "PAF", "PAI", "PAL",
            "PAQ", "PAR", "PLF", "PPF", "PPL", "PPM", "PPZ", "PSK",
        ],
        .drawATimeline: ["CHA", "CHC", "CHE", "CHF", "CHI", "CHM", "CHT", "CHW", "CHY"],
        .showDatesInFrench: [
            "CCL", "FAE", "FAF", "FCF", "FEF", "FFM", "FIF", "FLC", "FLO", "FRA", "FRL", "FSF",
        ],
    ]

    /// `whichCourse.britishColumbia`: whole codes, sorted by hand, because
    /// those codes' letters mean other things.
    static let britishColumbiaCourses: [PlantoirTip: [String]] = [
        .showAStatisticalPlot: ["MSTAT12"],
        .addAGeoGebraSketch: [
            "MMA--09", "MFMP-10", "MWPM-10", "MFOM-11", "MHOM-11", "MPREC11", "MWPM-11", "MAPM-12",
            "MCALC12", "MFOM-12", "MGEOM12", "MPREC12",
        ],
        .writeChemicalFormulas: ["MCH--11", "MCH--12"],
        .addAScienceSimulation: [
            "MSC--09", "MSC--10", "MESC-11", "MLFSC11", "MPH--11", "MATSC12", "MGEOL12", "MPH--12",
        ],
        .letStudentsRunAProgram: ["MADCS10", "MCST-10", "MCMPR11", "MMACS11", "MCMPR12", "MMACS12"],
        .letStudentsChangeACircuit: [
            "MADER09", "MTEAR10", "MTEK-11", "MTEL-11", "MTROB11", "MTEK-12", "MTEL-12", "MTMEC12",
            "MTROB12",
        ],
        .showA3DModel: [
            "MADDR09", "MADM-09", "MTDRF10", "MTMET10", "MENR-11", "MTDRF11", "MTMET11", "MENR-12",
            "MTDRF12", "MTICD12", "MTMCW12", "MTMET12",
        ],
        .drawATimeline: ["MWH-12"],
    ]

    /// Every code of each province's list.
    private static let ontarioCodes: Set<String> = codes(of: CourseCatalog.ontarioEntries)
    private static let britishColumbiaCodes: Set<String> = codes(of: CourseCatalog.britishColumbiaEntries)

    // MARK: - Functions

    /// The tip for a course's code, or nil: a code Plantoir does not know, or
    /// a course no tip suits.
    static func tip(forCourseCode typedCode: String) -> PlantoirTip? {
        let code: String = CourseCodeRule.normalized(typedCode)
        if britishColumbiaCodes.contains(code) {
            return tip(listing: code, in: britishColumbiaCourses)
        }
        if ontarioCodes.contains(code) || isAnOntarioCodeWithASchoolsEnding(code) {
            return tip(listing: String(code.prefix(3)), in: ontarioBeginnings)
        }
        return nil
    }

    /// Whether this Language and region is French.
    static func isFrench(_ locale: String) -> Bool {
        return locale.hasPrefix("fr")
    }

    /// `place.rule`: the subject tip whose place is ready in this window, or
    /// nil. A club never has one, whatever its code, nor a course kept for
    /// reference, nor a tip that still waits for its feature.
    static func tipWithItsPlaceReady(
        in window: Window, waiting: Set<PlantoirTip> = PlantoirTip.waitingForTheirFeature
    ) -> PlantoirTip? {
        if window.classPageScheme == .numbered || window.isKeptForReference {
            return nil
        }
        guard let tip = tip(forCourseCode: window.courseCode) else {
            return nil
        }
        if waiting.contains(tip) {
            return nil
        }
        let placeIsReady: Bool
        if tip == .showDatesInFrench {
            placeIsReady = window.selected == .courseSettings && !isFrench(window.locale)
        } else {
            placeIsReady = window.selected == .section && window.obsidianIsInstalled
        }
        return placeIsReady ? tip : nil
    }

    /// The subject tip whose control is in this window, ready or not, or nil.
    /// It is not asked whether Obsidian is installed, nor for a course that is
    /// in French already: choosing French is using that tip's feature, and
    /// does not take its place away.
    static func tipWithItsControlHere(in window: Window) -> PlantoirTip? {
        var ifNothingWereInTheWay: Window = window
        ifNothingWereInTheWay.obsidianIsInstalled = true
        ifNothingWereInTheWay.locale = "en-US"
        return tipWithItsPlaceReady(in: ifNothingWereInTheWay)
    }

    /// One letter or number after a complete Ontario code, as in MPM2DE
    /// (ruling 127, #1170). Ontario's only.
    private static func isAnOntarioCodeWithASchoolsEnding(_ code: String) -> Bool {
        guard code.count == 6, let ending = code.last else {
            return false
        }
        let isALetterOrNumber: Bool = ending.isASCII && (ending.isLetter || ending.isNumber)
        return isALetterOrNumber && ontarioCodes.contains(String(code.dropLast()))
    }

    private static func tip(listing wanted: String, in table: [PlantoirTip: [String]]) -> PlantoirTip? {
        for (tip, listed) in table {
            if listed.contains(wanted) {
                return tip
            }
        }
        return nil
    }

    private static func codes(of entries: [CourseCatalogEntry]) -> Set<String> {
        var found: Set<String> = []
        for entry in entries {
            found.insert(entry.code)
        }
        return found
    }
}

extension SubjectTips.Window {

    // MARK: - Initializer

    /// A window with this course selected, as it is now.
    @MainActor
    init(course: Course, selected: SubjectTips.Selection) {
        self.init(
            courseCode: course.configuration.courseCode,
            classPageScheme: course.configuration.classPageScheme,
            isKeptForReference: course.isKeptForReference,
            locale: course.configuration.locale,
            selected: selected,
            obsidianIsInstalled: FolderActions.obsidianIsInstalled
        )
    }
}
