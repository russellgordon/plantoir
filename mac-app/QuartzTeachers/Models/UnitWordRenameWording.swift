import Foundation

/// What a teacher reads while renaming a course's word for a unit — "Unit"
/// to "Module", say — after the course is already in use.
///
/// Authored in `contracts/shared-rules.json` → `specialNames.renameUnitWord`,
/// beside the folder rename's sentences, because it is the same kind of
/// sentence read in the same place: a sheet in Course Settings that commits
/// to disk straight away. Name these rather than quoting them.
nonisolated enum UnitWordRenameWording {

    // MARK: - Stored properties

    /// The label beside the current word in Course Settings, and above the
    /// field in the sheet — the wizard's own question, so a teacher meets one
    /// phrase for one idea.
    static let fieldLabel: String = "What do you call a unit?"

    /// The button that opens the sheet.
    static let renameButton: String = "Rename…"

    // What the sheet says before Rename is pressed, as rows (ruling 225.1;
    // `rows` in the contract).

    static let classPagesLabel: String = "Class pages"
    static let newNamesLabel: String = "New names"
    static let newClassPagesLabel: String = "New class pages"
    static let linksLabel: String = "Links"
    static let notChangedLabel: String = "Not changed"

    /// The value of the class pages' row, or the links', when there are none.
    static let none: String = "None"

    /// The one thing a teacher would otherwise report as a defect: a page
    /// called "Unit 2 Test", or a sentence saying "by the end of Unit 3",
    /// keeps its word.
    static let notChanged: String = "Other pages and sentences that mention a unit"

    static let problemEmpty: String =
        "Type the word this course uses for a unit."

    static let problemUnchanged: String =
        "That is already this course’s word."

    /// Shown while the plan is being worked out.
    static let lookingOver: String =
        "Looking over the course’s pages…"

    static let donePagesNone: String =
        "No class page needed renaming, so only this course’s settings changed."

    static let donePagesOne: String =
        "One class page was renamed."

    static let doneLinksNone: String =
        "No links needed updating."

    static let doneLinksOne: String =
        "One link was updated to match."

    static let donePublish: String =
        "Deploy each section for its website to use the new names."

    static let doneBackup: String =
        "A backup of the whole course was saved first, and is listed under Backups."

    // MARK: - Functions

    static func sheetTitle(for word: String) -> String {
        return "Rename “\(word)”"
    }

    /// The caption under the row in Course Settings, in the course's CURRENT
    /// word — a literal "Unit" here would lie the moment a rename landed.
    static func rowCaption(word: String) -> String {
        return "Class pages are named “\(word) 1, Day 1”."
    }

    /// The caption in the course's own SHAPE: a numbered course (#267) has
    /// no page called “Week 1, Day 1”, so it hears its own.
    static func rowCaption(naming: ClassPageNaming, noun: ClassNoun) -> String {
        if naming.isNumbered {
            return "\(noun.singularCapitalized) pages are named “\(naming.word) 1”, “\(naming.word) 2” and so on."
        }
        return rowCaption(word: naming.word)
    }

    /// Under a numbered course's word, beside a disabled Rename… button:
    /// a club's words are chosen in the wizard and are not switchable
    /// afterwards (Russell, 2026-09-24). See `renameLockedNumberedWhy` in
    /// `contracts/shared-rules.json`.
    static let renameLockedNumbered: String =
        "This course numbers its pages one after another, so its word was chosen when the course was made and cannot be renamed here."

    /// A rename that stopped part way must be finished with the SAME word.
    /// Any other word would plan from the old word alone, leave the pages
    /// already moved matching neither, and end with three words in one course.
    static func problemMustFinishFirst(target: String) -> String {
        return "Plantoir is part way through renaming to “\(target)”. Finish that first — press Rename with “\(target)” — and then rename again."
    }

    /// Nothing was renamed, because a place could not be written to (ruling
    /// 211.25E; `problems.recordNotWritten`), in two parts, as an alert says
    /// it: the title, then the smaller text under it (ruling 219.1). The
    /// computer's own report goes in the activity record.
    static let notRenamedTitle: String = "Nothing was renamed, because the working folder could not be written to."
    static let notRenamedWhatToDo: String = "Check that it is available, then try again."

    /// The same two parts when the disk is full, wherever it filled (ruling
    /// 224.3; `problems.aFullDisk`).
    static let diskIsFullTitle: String = "Nothing was renamed, because this Mac’s disk is full."
    static let diskIsFullWhatToDo: String = "Make some room, then choose Try Again."

    /// Links the rename could not follow because their page could not be
    /// written. Said, because the teacher was shown a count and would
    /// otherwise be told a smaller one with no explanation.
    static func doneLinksNotWritten(pages: Int) -> String {
        if pages == 1 {
            return "One page could not be written, so its links still use the old names."
        }
        return "\(pages) pages could not be written, so their links still use the old names."
    }

    static func problemPageInTheWay(courseCode: String, sectionNumber: Int, name: String) -> String {
        return "\(courseCode) Section \(sectionNumber) already has a page called “\(name)”, so the pages cannot be renamed. Move or rename that page first."
    }

    static func problemPageUnreadable(courseCode: String, sectionNumber: Int, name: String) -> String {
        return "“\(name)” in \(courseCode) Section \(sectionNumber) could not be read, so nothing was renamed. Wait for the working folder to finish syncing, then try again."
    }

    /// The same shape as restoring a backup uses, because it is the same
    /// situation: a build copies the course's pages, and copying half of a
    /// rename builds a site with two numbering schemes.
    static func problemBusy(courseCode: String) -> String {
        return "\(courseCode) is previewing or deploying right now. Stop that first, then rename."
    }

    /// What would be renamed, as rows that follow the word in the box. Only a
    /// value changes as the teacher types: which rows there are is decided by
    /// the pages found, so none comes or goes under her. An empty box reads as
    /// the course's present word.
    static func rows(for survey: UnitWordSurvey, currentWord: String, typed: String) -> [FactsQuestionRow] {
        var newWord: String = typed.trimmingCharacters(in: .whitespaces)
        if newWord.isEmpty {
            newWord = currentWord
        }
        let notChangedRow: FactsQuestionRow = FactsQuestionRow(label: notChangedLabel, value: notChanged)
        if survey.pages == 0 {
            // Only the course's settings change, so nothing is said of links.
            return [
                FactsQuestionRow(label: classPagesLabel, value: none),
                FactsQuestionRow(label: newClassPagesLabel, value: "“\(newWord) 1, Day 1” and so on"),
                notChangedRow,
            ]
        }
        return [
            FactsQuestionRow(label: classPagesLabel, value: "\(survey.pages), in \(sectionsPhrase(survey.sections))"),
            FactsQuestionRow(label: newNamesLabel, value: "“\(currentWord) 1, Day 1” becomes “\(newWord) 1, Day 1”"),
            FactsQuestionRow(label: linksLabel, value: linksToChange(count: survey.links)),
            notChangedRow,
        ]
    }

    /// The value of the links' row.
    static func linksToChange(count: Int) -> String {
        if count == 0 {
            return none
        }
        return "\(count), changed to match"
    }

    static func done(from old: String, to new: String) -> String {
        return "“\(old)” is now “\(new)”."
    }

    static func donePages(count: Int) -> String {
        if count == 0 {
            return donePagesNone
        }
        if count == 1 {
            return donePagesOne
        }
        return "\(count) class pages were renamed."
    }

    static func doneLinks(count: Int) -> String {
        if count == 0 {
            return doneLinksNone
        }
        if count == 1 {
            return doneLinksOne
        }
        return "\(count) links were updated to match."
    }

    /// The whole sentence a teacher reads after it worked.
    static func doneSentence(
        from old: String, to new: String, pages: Int, links: Int, pagesNotWritten: Int = 0
    ) -> String {
        var pieces: [String] = [done(from: old, to: new), donePages(count: pages)]
        // Links are reported whenever any were touched, not only when a page
        // moved: finishing a rename that stopped during its link pass moves
        // nothing and rewrites plenty.
        if pages > 0 || links > 0 || pagesNotWritten > 0 {
            pieces.append(doneLinks(count: links))
            if pagesNotWritten > 0 {
                pieces.append(doneLinksNotWritten(pages: pagesNotWritten))
            }
            pieces.append(donePublish)
        }
        pieces.append(doneBackup)
        return pieces.joined(separator: " ")
    }

    /// Shown in the sheet when a rename got part way and stopped.
    static func interruptedRename(from old: String, to new: String) -> String {
        return "Plantoir started renaming “\(old)” to “\(new)” and did not finish — some class pages have the new word, and this course’s settings still use the old one. Press Rename to finish."
    }

    /// The count that moved, and the page that stopped it — a bare error would
    /// leave a teacher with a course half renamed and no idea which half.
    static func halfDone(renamed: Int, of total: Int, stoppedAt name: String, reason: String) -> String {
        return "Plantoir renamed \(renamed) of \(total) class pages and then could not rename “\(name)”: \(reason). Press Rename to finish the rest."
    }

    /// The pages HAVE been renamed, so this is not "the rename failed" — it is
    /// a rename whose bookkeeping did not land.
    static func settingsNotWritten(new: String, reason: String) -> String {
        return "Every class page now says “\(new)”, but Plantoir could not write the change to this course’s settings: \(reason). Press Rename to finish."
    }

    /// "Section 1", "Sections 1 and 3", "Sections 1, 2 and 4".
    static func sectionsPhrase(_ numbers: [Int]) -> String {
        var spelled: [String] = []
        for number in numbers {
            spelled.append("\(number)")
        }
        if spelled.isEmpty {
            return "no section"
        }
        if spelled.count == 1 {
            return "Section \(spelled[0])"
        }
        var allButLast: [String] = []
        for index in 0..<(spelled.count - 1) {
            allButLast.append(spelled[index])
        }
        return "Sections " + allButLast.joined(separator: ", ") + " and " + spelled[spelled.count - 1]
    }
}
