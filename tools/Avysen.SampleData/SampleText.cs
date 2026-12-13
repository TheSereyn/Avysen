namespace Avysen.SampleData;

/// <summary>
/// Made-up names and task titles. Everything here is invented and generic: no real people,
/// places or organisations.
/// </summary>
internal static class SampleText
{
    /// <summary>The area tree: each top-level area, its sub-areas, and the tasks that fit under it.</summary>
    public static readonly AreaTheme[] Areas =
    [
        new("Home", ["Garden", "Repairs", "Errands"],
        [
            "Fix the dripping kitchen tap", "Book the boiler service", "Clear out the garage", "Mow the lawn",
            "Repaint the back door", "Order a new doormat", "Replace the hallway bulb", "Clean the gutters",
            "Plant the spring bulbs", "Prune the apple tree", "Return the library books", "Pick up the dry cleaning",
            "Buy picture hooks", "Sort the recycling", "Defrost the freezer", "Oil the gate hinges",
            "Measure the window for blinds", "Collect the parcel from the depot", "Water the tomatoes", "Rake the leaves",
        ]),
        new("Work", ["Clients", "Admin", "Team"],
        [
            "Draft the quarterly report", "Reply to the supplier about delivery dates", "Prepare slides for the review",
            "Update the project timeline", "Send the invoice for October", "File the expense claims", "Book the meeting room",
            "Review the onboarding checklist", "Write up the workshop notes", "Plan the team offsite", "Check the contract renewal date",
            "Archive last year's shared folders", "Schedule one-to-ones", "Share the release notes", "Fix the broken report filter",
            "Follow up on the proposal", "Answer the support backlog", "Order new business cards", "Update the risk register",
            "Tidy the shared drive",
        ]),
        new("Health", [],
        [
            "Book a dentist check-up", "Renew the prescription", "Go for a run", "Stretch for ten minutes",
            "Book an eye test", "Refill the first aid kit", "Plan meals for the week", "Walk to the shops instead of driving",
            "Try the new yoga class", "Drink more water",
        ]),
        new("Finance", [],
        [
            "Pay the electricity bill", "Check the bank statement", "Renew the car insurance", "Compare broadband deals",
            "Submit the tax return", "Cancel the unused subscription", "Set up the savings transfer", "Update the household budget",
            "Claim the warranty refund", "Shred old paperwork",
        ]),
        new("Learning", [],
        [
            "Finish the chapter on databases", "Practise Spanish for fifteen minutes", "Watch the recorded lecture",
            "Write notes on the course module", "Sign up for the evening class", "Read the article on sleep",
            "Try the next coding exercise", "Review flashcards", "Find a book on bird identification", "Summarise what I learned this week",
        ]),
        new("Hobbies", ["Photography", "Cycling"],
        [
            "Clean the camera lens", "Back up the photo library", "Print photos for the album", "Plan a sunrise walk",
            "Pump up the bike tyres", "Replace the chain", "Plan a weekend ride", "Clean and lube the bike",
            "Sort holiday photos", "Buy a new memory card", "Fix the puncture", "Edit the landscape shots",
        ]),
    ];

    /// <summary>Tasks that belong in no particular area.</summary>
    public static readonly string[] Loose =
    [
        "Call the plumber back", "Buy a birthday card", "Look into the noise from the car", "Book the train tickets",
        "Find the spare keys", "Reply to the neighbour about the fence", "Charge the power bank", "Renew the passport",
    ];

    /// <summary>Steps that fit under most tasks.</summary>
    public static readonly string[] Steps =
    [
        "Check what's needed", "Get a quote", "Ask for a second opinion", "Write a short list", "Set aside an hour",
        "Find the paperwork", "Make the call", "Confirm the date", "Tell everyone it's done", "Put it in the calendar",
        "Buy the parts", "Take photos before starting",
    ];

    /// <summary>The first words of a page's title; a subject follows.</summary>
    public static readonly string[] PageKinds =
    [
        "Notes on", "Plan for", "Ideas for", "Checklist for", "Questions about", "Summary of", "Reading list for",
        "Decisions about", "Meeting about", "Research into", "Draft of", "Ideas about", "Log of", "How to handle",
    ];

    /// <summary>What a page's title is about.</summary>
    public static readonly string[] PageSubjects =
    [
        "the kitchen", "the garden", "the quarterly report", "the spring trip", "the new bike", "the budget", "the course",
        "the team offsite", "the photo library", "the boiler", "the garage", "the reading group", "the weekly review",
        "the meal plan", "the language course", "the allotment", "the house move", "the supplier contract", "the workshop",
        "the tax return", "the wardrobe", "the shed", "the book club", "the recipe collection", "the training plan",
        "the website", "the move to the loft", "the car service", "the birthday party", "the summer reading",
    ];

    /// <summary>Short notes, added to some tasks.</summary>
    public static readonly string[] Notes =
    [
        "Not urgent, but don't let it slide past the end of the month.",
        "Last time this took about an hour.",
        "Check the receipt in the drawer first.",
        "Ask about evening availability.",
        "Keep the reference number handy.",
        "Needs a dry day.",
        "Compare at least two options.",
        "Can be done in a lunch break.",
    ];
}

/// <summary>A top-level area, its sub-areas and titles for tasks in any of them.</summary>
internal sealed record AreaTheme(string Name, string[] SubAreas, string[] Titles);
