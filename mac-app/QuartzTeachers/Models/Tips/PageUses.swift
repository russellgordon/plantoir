import Foundation

/// Whether a tip about something written on a page has been used, read from
/// the pages (#1194; `contracts/shared-rules.json` →
/// `tips.subjectTips.usedInPages`). It counts whoever typed it, but not on a
/// page that is as Plantoir wrote it.
nonisolated enum PageUses {

    // MARK: - Types

    /// What one reading of the pages looks for.
    struct Reading: Equatable, Sendable {

        // MARK: - Stored properties

        let tip: PlantoirTip
        /// Every course of the working folder but those kept for reference.
        let courseFolders: [URL]
        /// Only a page changed since then counts.
        let countingBegan: Date
    }

    // MARK: - Stored properties

    private static let chemicalFormula: NSRegularExpression? = try? NSRegularExpression(pattern: #"\\ce\{"#)

    // MARK: - Functions: what a page holds

    /// Whether the use of this tip's feature is read from the pages. A tip
    /// that waits for its feature has no reader: the piece that finishes the
    /// feature adds one here and in `holds`.
    static func isReadFromPages(_ tip: PlantoirTip) -> Bool {
        switch tip {
        case .printAPageAsAHandout, .showAStatisticalPlot, .addAGeoGebraSketch, .writeChemicalFormulas,
             .addAScienceSimulation, .letStudentsRunAProgram, .letStudentsChangeACircuit, .showA3DModel,
             .writeMusicStudentsCanHear, .putAVideoOnAPage, .drawATimeline:
            return true
        case .newToPlantoir, .planYourUnits, .seeWhatYourCourseCovers, .findAnswersInHelp,
             .revisePagesWithAnAssistant, .seeTheWebsiteInYourFolder, .tipsCanBeTurnedOff,
             .showDatesInFrench:
            return false
        }
    }

    /// Whether a page's bytes hold what the tip is about (`holds`). A page
    /// that is not UTF-8 holds nothing.
    static func holds(_ tip: PlantoirTip, page: Data) -> Bool {
        guard let text = PagesAsTheyCame.text(of: page) else {
            return false
        }
        switch tip {
        case .printAPageAsAHandout:
            return PagesAsTheyCame.isOn("printable", in: text)
        case .showAStatisticalPlot:
            return holdsABlock("plot", in: text)
        case .addAGeoGebraSketch:
            return holdsABlock("geogebra", in: text)
        case .writeChemicalFormulas:
            return holdsAChemicalFormula(text)
        case .addAScienceSimulation:
            return holdsABlock("phet", in: text)
        case .letStudentsRunAProgram:
            return PagesAsTheyCame.isOn("codeRunner", in: text) && CodeRunnerBlocks.areOn(text)
        case .letStudentsChangeACircuit:
            return holdsABlock("circuit", in: text)
        case .showA3DModel:
            return holdsABlock("3d", in: text) || ModelEmbeds.areOn(text)
        case .writeMusicStudentsCanHear:
            return holdsABlock("abc", in: text) || holdsABlock("music-abc", in: text)
        case .putAVideoOnAPage:
            return VideoAddresses.areOn(text)
        case .drawATimeline:
            return holdsATimeline(text)
        case .newToPlantoir, .planYourUnits, .seeWhatYourCourseCovers, .findAnswersInHelp,
             .revisePagesWithAnAssistant, .seeTheWebsiteInYourFolder, .tipsCanBeTurnedOff,
             .showDatesInFrench:
            return false
        }
    }

    private static func holdsABlock(_ language: String, in text: String) -> Bool {
        return !FigureFenceScan.kinds(in: text, among: [language]).isEmpty
    }

    private static func holdsAChemicalFormula(_ text: String) -> Bool {
        guard text.contains("\\ce{"), let chemicalFormula else {
            return false
        }
        let code: [NSRange] = MarkdownCode.notALinkRanges(in: text)
        return !MarkdownCode.matches(of: chemicalFormula, in: text, outside: code).isEmpty
    }

    private static func holdsATimeline(_ text: String) -> Bool {
        if !text.contains("timeline") {
            return false
        }
        for block in FigureFenceScan.blocks(in: text) {
            if !block.nested && block.lang == "mermaid" && isATimeline(block.lines) {
                return true
            }
        }
        return false
    }

    /// Whether a diagram's first line says it is a timeline, past blank
    /// lines, its own settings and its comments.
    private static func isATimeline(_ diagram: [String]) -> Bool {
        var isInSettings: Bool = false
        var hasMetAnything: Bool = false
        for line in diagram {
            let bare: String = line.trimmingCharacters(in: .whitespaces)
            if bare == "---" && (isInSettings || !hasMetAnything) {
                isInSettings.toggle()
                hasMetAnything = true
                continue
            }
            if isInSettings || bare.isEmpty || bare.hasPrefix("%%") {
                continue
            }
            return bare == "timeline" || bare.hasPrefix("timeline ") || bare.hasPrefix("timeline\t")
        }
        return false
    }

    // MARK: - Functions: which pages count

    /// `isUsed`, off the thread that draws.
    @concurrent
    static func isUsedReadOffTheMainThread(_ reading: Reading) async -> Bool {
        return isUsed(reading)
    }

    /// Whether a page that counts holds what the tip is about
    /// (`countsCases`): one changed since counting began, and not as it came.
    static func isUsed(_ reading: Reading) -> Bool {
        for courseFolder in reading.courseFolders {
            var digests: Set<String>?
            for page in ClassPages.markdownPages(under: courseFolder) {
                guard wasChanged(page, since: reading.countingBegan), let bytes = readIfHere(page),
                      holds(reading.tip, page: bytes) else {
                    continue
                }
                let known: Set<String> = digests
                    ?? PagesAsTheyCame.digests(in: readIfHere(PagesAsTheyCame.recordURL(inCourseAt: courseFolder)))
                digests = known
                if !PagesAsTheyCame.isAsItCame(bytes, digests: known) {
                    return true
                }
            }
        }
        return false
    }

    private static func wasChanged(_ page: URL, since moment: Date) -> Bool {
        let attributes: [FileAttributeKey: Any]? = try? FileManager.default.attributesOfItem(atPath: page.path)
        guard let changed = attributes?[.modificationDate] as? Date else {
            return false
        }
        return changed > moment
    }

    /// A file's bytes when it is on this Mac and can be read, else nil: one
    /// in the cloud is never opened, which would bring it down.
    static func readIfHere(_ file: URL) -> Data? {
        if ObsidianFigureAddOns.pageIsEvicted(file) {
            return nil
        }
        return try? Data(contentsOf: file)
    }
}
