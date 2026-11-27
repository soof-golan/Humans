# Common Thread

A clickable mockup of a proposed look for Humans. It is one HTML file with invented data. It changes nothing in the app.

The look departs from the direction in [`../DESIGN.md`](../DESIGN.md). It is a proposal to react to, and it does not change that document.

## How to view it

1. Download `index.html` from this folder, or clone the branch.
2. Open the file in a browser. No build, server or database is needed.
3. Click around. Sign up for a shift, join a team, favourite a workshop, edit the profile.
4. Choose "Reset the mockup" in the account menu to start over.

The page loads its two typefaces from Google Fonts, so it needs an internet connection. Codeberg shows the file as source code, so open it locally.

## The idea

One thread runs through the whole portal. In German, "der rote Faden" is the thread that holds a story together. Here it is rosa, and it stands for what ties the community together.

Type sits straight on the paper. There are no cards, gradients, icons or emoji. Headings use Fraunces and body text uses Instrument Sans. The colours come from the purple and rosa palette in `src/Humans.Web/wwwroot/css/palettes/kiezburn.css`.

Nothing moves at rest. Threads move when something happens.

| Place | At rest | When something happens |
|---|---|---|
| Navigation and tabs | One line under the words, with a loop under the current one | The loop slides along the line to the chosen word. Hovering a word raises a bump under it |
| Headings | The line runs on after the last word and throws three loops | The line draws itself when the page opens |
| Blocks | A thin rule on top with one small knot | The rule draws itself. A click on a control sends a wave along it |
| Things to do | An open task is a tangle | Completing it pulls the thread straight and on through the title |
| Shifts, teams, Kieze, favourites | An untied thread beside the action | Committing ties a bow. A half tied bow waits for approval |
| Progress | One loop per filled slot | A change runs through the loops as a wave |
| Kieze | Each Kiez has a knot drawing in place of a photo | The drawing reshapes itself while the pointer is on its card |
| Background | One long pale thread with four loops | The loops slide to other places on a page or tab change |
| A good moment | Nothing | The thread circles the control that was used, then unwinds |

On a phone the navigation words sit on their own row and scroll sideways, and each shift is a stacked block.

## What the mockup covers

Dashboard, Co-create (shifts), Teams, Kieze, Workshops, Calendar, Placement, Budget, Roles, Profile, Agreements, notifications and the account menu.

## Where it differs from the app

- Workshops uses tabs on the page. The app uses a dropdown in the navigation.
- Pages such as Governance, Settings and Register Kiez show a placeholder.
- City is left out of the navigation.
- Nothing is sent to a server. State lives in the local storage of the browser.

## How it is built

The page has three parts: a stylesheet, page templates over invented data, and the `TH` engine that draws the threads. A thread is a baseline with features on it. Each feature has an amount on a spring. At 0 the line is straight, and at 1 it is the full loop, bow or tangle. Tying and untying are the same motion in reverse.
