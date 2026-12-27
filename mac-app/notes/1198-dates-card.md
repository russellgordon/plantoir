# The dates card for a day's class, from the plan too (#1198)

- **The fault.** With "asks before changing" on (the default), "Publish tomorrow's class" runs `plan_publish_class_on` first, and a plan that refuses ends the turn. Only `publish_class_on` offered the dates, so a teacher with none on file was told no class was found and saw no Add Dates… card.
- **The rule.** The plan and the change share `offerTheDatesIfNoneAreOnFile`: the card shows for "no class on that day" only when no dates are on file.
- **In a club** the plan's answer now says "meeting", as the change's did, so it agrees with the card beneath it. The model still reads the class form (#267).
- **Duplicate** already offered the card from both; it is now tested in both, in both nouns.
- **Tests.** `ClassDatesOfferTests`, typed into the window's own agent with the setting on and off.
