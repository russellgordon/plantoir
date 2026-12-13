# #899 night-5 / #912 night-5w, Windows (Win-5): New Course claims its name

Started 15:19, hard stop 16:19 (2026-12-13). Base `origin/dev` 4772789b3.
Branch `issue/899-wu4c-n5-new-course-claims-its-name`. Win-6 stacks on this head;
the two merge in one window.

## The one invariant

New Course claims its course's name (`ReferenceStaging.ClaimTheNextFreeName`)
before it writes anything. When another window or another copy of Plantoir is
already making that course, it is made as the next free name the Finder's way
("ICS3U 2", then "ICS3U 3"): folder AND `course_code` both become that name,
nothing is shown, and the claim is given back last on every path.

## What changed

- `NewCourseCreator.CreateCourse`: after the readiness checks, an existing
  folder at the plain name is refused with the wizard's sentence
  (`CourseCodeValidator.AlreadyExists`, the same words the validator already
  showed, now in one place) and nothing is claimed. Then the claim; a claim
  that could not start returns its own reason (`Claim.Reason`), no new
  sentence. The rest moved into `MakeTheClaimedCourse`, inside a `finally`
  that removes the claim's empty staging folder and gives the claim back.
- The claimed name, when it differs, is written as `course_code` (on a copy of
  the configuration) before `course_config.json` is written and before setup
  reads it; `_courseCode` becomes it, so the course folder, the `course
  created` line and setup's course-code answer all use it.
- `NewCourseCreator.CourseCode` (new): the wizard reads the code it made from
  the creator after the run (`NewCourseDialog`: `CreatedCourseCode =
  _creator.CourseCode`), never the field typed (the Mac: `courseCode =
  run.claimName`).
- Where the course lands and when the `course created` line is written are
  unchanged here (Win-6).

## Tests

`NewCourseClaimTests` (4). The two give-back tests are red at the tests-first
commit through their landing assertion ("ICS3U 2" exists), since with no claim
at all the name is trivially free; the existing-folder case is red too, because
before this piece only the wizard's field refused it, not the creator.

## Must-fail rows

`vm-tools/guest/899-wu4c-n5-mustfail.json`, 3 rows; each `old` found once at
the head. Not run by the writer.

## Parked

None.

## Set aside

- Two machines on one synced folder making ICS3U at the same moment (brief).
- Window 1 has already written `courses/ICS3U` (direct landing, before Win-6)
  while window 2 asks: window 2 is told "A course named ICS3U already exists…"
  rather than making "ICS3U 2". Reached by pressing Create in two windows a
  moment apart; goes away when Win-6 builds in the staged folder.
