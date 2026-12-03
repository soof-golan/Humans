<!-- freshness:triggers
  src/Humans.Web/wwwroot/css/tokens.css
  src/Humans.Web/wwwroot/css/palettes/**
  src/Humans.Web/wwwroot/js/palettes/**
  src/Humans.Base/Views/Shared/_Palette.cshtml
  src/Humans.Base/Views/Shared/_PaletteScript.cshtml
  src/Humans.Web/Views/Shared/_Layout.cshtml
  src/Humans.Web/wwwroot/css/site.css
-->
<!-- freshness:flag-on-change
  What a palette file can and cannot change, and where its script loads — review when tokens.css gains or renames colour tokens, when a palette gains or drops a script, when a layout stops rendering the _Palette or _PaletteScript partial, or when the member layout's header or site.css's base overflow rules change, which the pinned top bar relies on.
-->

# Deployment Palette

## Business Context

Every colour on the site comes from the `--h-*` custom properties in
`wwwroot/css/tokens.css`: parchment, aged ink and gold. Another organisation running
Humans wants its own colours, and may want its own look, without forking the stylesheets.

## How it works

`Branding:Palette` (environment variable `Branding__Palette`) names a stylesheet in
`src/Humans.Web/wwwroot/css/palettes/`. The `_Palette` partial in `Humans.Base` renders
a `<link>` to it, and every layout (`_Layout`, `_AdminLayout`, `_GateLayout`) includes
that partial right after `site.css`, so the palette file wins by source order.
`_TourLayout` includes it after `tour.css`.

A palette may also ship a script, `src/Humans.Web/wwwroot/js/palettes/<palette>.js`. The
`_PaletteScript` partial renders a deferred `<script>` for it, and the layouts that load
`site.js` (`_Layout`, `_AdminLayout`) include that partial right after `site.js`.

- Unset, or a name with no shipped file, changes nothing. A palette with a stylesheet and
  no script loads no script.
- The name is restricted to lowercase letters, digits and hyphens and must match a file
  that ships in the build: the setting picks a reviewed stylesheet, it never carries CSS.
- The key shows on `/Debug/Configuration` under **Branding**.

## Writing a palette

A palette file starts with one `:root` block that restates tokens. `palettes/kiezburn.css`
is the worked example. It needs:

- the raw surface, ink, accent and secondary-text tokens (`--h-parchment*`, `--h-aged-ink*`,
  `--h-gold*`, `--h-sepia*`, `--h-umber`, `--h-vellum`, `--h-border*`, `--h-warm-white`).
  The semantic tokens (`--h-text`, `--h-bg`, `--h-accent`, …), the shadows, the focus ring
  and every tint and hover wash follow by themselves through `color-mix()`;
- the `--h-*-rgb` twin of each hex token it changes (`--h-aged-ink-rgb`,
  `--h-gold-dark-rgb`, `--h-sepia-rgb`, `--h-vellum-rgb`): Bootstrap's `text-*`, `bg-*`
  and `link-*` utilities take `r, g, b`, which CSS cannot derive from a hex.

Optional, each with a default that keeps the stock look:

- `--h-nav-restricted`, the "Admin" link in the top nav (defaults to `--h-amber`);
- status colours (`--h-sage*`, `--h-amber*`, `--h-rust*`, `--h-blue-muted*`, `--h-alert-*`)
  and their `-rgb` twins, the neutral form greys (`--h-muted-*`), chart colours
  (`--h-chart-*`) and map markers (`--h-map-*`);
- the gate kiosk chrome (`--h-gate-bg`, `--h-gate-ink`, `--h-gate-slate*`, `--h-gate-deep`,
  `--h-gate-text-muted`, `--h-gate-border`). Leave the verdict fills (`--h-gate-admit`,
  `--h-gate-stop`, `--h-gate-caution`) alone unless the replacement is as legible in
  direct sun with white text;
- the tour page's own `--tour-*` tokens, defined in `tour.css`.

`--h-gold-dark` carries white button text and `--h-sepia` is body-size secondary text:
keep both at 4.5:1 contrast or better against what they sit on.

### Restyling components

A palette may go past colours and restyle the components: type, shapes, cards, controls.
`palettes/kiezburn.css` does. It is the Common Thread look specified by the mockup in
[`docs/design/common-thread/`](../../design/common-thread/README.md). The default look stays
as it is: a palette changes nothing in `tokens.css` or `site.css`.

- **Fonts** load with an `@import` at the top of the palette file and reach the page through
  `--h-font-display` and `--h-font-body`.
- **Tokens before rules.** Restate a token where one carries the property (`--h-grain`,
  `--h-shadow*`, `--h-radius*`, the Bootstrap `--bs-btn-*`, `--bs-table-*` and
  `--bs-list-group-*` variables) and write a component rule only for what is left.
- **Every colour is a token**, including a colour the palette adds (`--h-thread`,
  `--h-thread-ink`, `--h-stitch` in kiezburn). A palette script takes its colours from the
  stylesheet and holds no colour of its own.
- **Scope the look.** The `:root` tokens reach every layout. Component rules written for
  the member shell would break the admin shell, the gate kiosk and the tour page, which
  have their own stylesheets. kiezburn nests all of its component rules in
  `:where(body:not(.admin-shell, .gate-kiosk, .tour-body))`: those three layouts take the
  colours and keep the default shapes and type. `:where()` adds no specificity, so a rule
  wins over `site.css` by source order and loses to a page's own more specific rule.
- **`!important`** only against an `!important` in `site.css` or in a Bootstrap utility
  class. The header of the look block lists where.
- **Colours set inline stay.** A badge with an inline `background-color` (a team colour)
  keeps it.
- **A pinned top bar** is `position: sticky` on the layout's `body > header`. It works
  because `site.css` lets the window scroll: `html, body { overflow-x: clip }` keeps the
  body from becoming a scroll container, with `overflow-x: hidden` before it for browsers
  without `clip`, where the bar scrolls with the page. kiezburn pins the bar on the paper,
  under dropdowns, dialogs, toasts and the cookie notice, and sets `scroll-padding-top`
  so a jump to an anchor stops below it. Below 900 px the bar has two rows: kiezburn.js
  sets `data-nav-tucked` on the header while the member scrolls down, and the stylesheet
  slides the logo row out of sight by `--nav-tuck`, keeping the row of words with its
  thread. Scrolling up, the top of the page, an open menu of the bar or keyboard focus
  inside it bring the row back.

### Shipping a script

A palette script draws what a stylesheet cannot. `js/palettes/kiezburn.js` draws the
threads of the Common Thread look: the line under the navigation and under tabs with a
loop under the current word, the line after a page's `h1`, the rule on top of each block,
progress counted in loops, two copper wires down the margins of the page, a bow beside every
control that commits the member to something, a tangle on each open task, a knot drawing
for each Kiez without a photo, and a ring around the control that was used when a
commitment succeeds. It also spins the logo counterclockwise while the pointer rests on
it, and lets it swing back upright like a weighted disc when the pointer leaves.

Every thread is copper: `--thread` is copper, and the threads are SVG lines. The margin wires
behind the page are drawn in three dimensions with three.js where the page is used with a
mouse or trackpad (`pointer: fine`) and WebGL is there: four strands twisted round the drawn
line as metal tubes, a glint from a light that follows the pointer and a soft shadow. three.js
0.170.0 loads from jsDelivr once per page, only when margin wires are drawn, so a phone and a
touch screen never load it. Its own canvas, inside the wires' SVG, holds a band of the page
around the window and is drawn again when a scroll nears the band's edge. Until it has loaded,
or where it cannot load, the margin wires are drawn as twisted copper SVG lines. Moving from
page to page crossfades (`@view-transition`), except under `prefers-reduced-motion`. Behind the page,
two wires run from under the pinned top bar down the margins beside the page's column (the
`.container` round `main`) to the foot of the page. Each wanders across its margin, with big
loops at its bends, smaller loops and tangles in between, and the right one draws one heart
in the first window's height of the page. They are laid
on the page and scroll with it. Each only ever runs downwards, so neither crosses itself or
the other except within a loop. A margin under 36 pixels gets no wire, and below 900 pixels
of width there are none.

The kiezburn member pages sit on a deep indigo. The look block restates the surface and ink
tokens with light ink on dark surfaces, restates every token that derives from them, and
sets `color-scheme: dark`. The admin shell, the gate kiosk and the tour page keep the light
values on `:root`.

On the indigo every word meets 4.5:1 contrast, secondary words included, and the solid
accent and danger fills carry indigo words at the same ratio. Body text sets at 1rem and
small capital labels at 0.78rem. Keyboard focus shows as a 2px light lilac ring. With
`prefers-contrast: more`, secondary words take the body ink, the body ink turns white and
rules stand out further. The margin wires measure the page without its scrollbar, so a
classic scrollbar never covers the right one.

- It works on the existing markup, found by selector (`.navbar`, `main h1`, `.card`,
  `.stat`, `.nav-tabs`, `.nav-pills`, `.progress`), and on the `data-thread` hooks below.
  It appends only `aria-hidden` SVG elements, sets one custom property on a knot box, and
  sets `data-thread-drawn` on the root element once it has drawn the page.
- The stylesheet decides where it runs: `kiezburn.js` draws only where the stylesheet sets
  `--thread-draw` on `body`, so it does nothing in the admin shell.
- The page is whole without it. Where the script has not drawn, the stylesheet shows a
  plain line under the navigation, a plain underline on the current tab and a thin
  progress bar, and every control, task and placeholder keeps its words and icons. Once
  `data-thread-drawn` is set, a progress bar the script threads (one fill, no words, a
  value) takes its threaded shape before its loops are drawn, so the thin bar never shows
  first.
- Nothing moves at rest. A thread moves when a page opens, under the pointer, or after a
  click on a control. The margin wires keep their course on every page and throw each page's
  own loops: on the first page of a visit the loops tie in, on the next ones they slide from
  their places on the last page while a wave runs down each wire.
  Under `prefers-reduced-motion` nothing moves and the glint stays put.
- Every navigation is a full page load, so the script keeps what must carry over in
  `sessionStorage` (keys starting with `thread:`): the place of a sliding loop, how far
  each bow is tied, each task's state and the control a form just submitted.
- Content that a script swaps in after the page loaded, such as a table row, gets its
  threads from a `MutationObserver`, so a bow in a swapped row ties from where it was.
- A part that has no size when it would be drawn, in a closed collapse, tab, dialog or
  `<details>` or in a row a script hides, waits on a `ResizeObserver`. It is drawn in the
  first frame it has a size, before that frame is painted, and nothing else on the page is
  drawn again.
- It is served from the site's own origin, so the content security policy needs no change.

#### Hooks in views

The hooks are `data-*` attributes. No stylesheet of the default look reads them, so they
change nothing there.

| Hook | Meaning | Used in |
|---|---|---|
| `data-thread="bow"`, `data-thread-key`, `data-thread-state` | A control that commits the member to something, or undoes a commitment. The script ties a bow before its words: `open` is a straight thread, `pending` (waiting for approval) half tied, `done` tied. The key names the commitment (`shift:<id>`, `rota:<id>`, `range:<signup block id>`, `team:<id>`, `kiez:<id>`, `fav:<event>:<day>`), so the same bow on the next page, or in a swapped row, ties from where it was. A toggle without `data-thread-state`, or with an empty one, follows its `aria-pressed`. | Shifts `_ShiftToggleButton`, `_EventRotaRow`, `_BuildStrikeRotaRow` and `_BuildStrikeRotaTable` (sign-up controls and the signed-up badges of the form mode) and `Mine` (Bail and Withdraw), Teams `Details` and `Join`, Camps `Details`, Events `_FavouriteButton` (the toggle, and the remove control on My Schedule) |
| `data-thread="todo"`, `data-thread-key`, `data-thread-state` | A task in "Things to do", `open` or `done`, keyed by its contributing entry's key. Inside it, `data-thread-part="mark"` is the slot for the tangle and `data-thread-part="title"` the words the done thread runs through. | `Components/ThingsToDo` |
| `data-thread="knot"`, `data-thread-seed` | A Kiez without a photo. The script draws the Kiez's own knot drawing, picked by the seed (the Kiez id), and sets `--knot-tint` (0 to 1) for its colour. | Camps `_CampCard` (the placeholder) and `Details` (an empty box in place of the photos) |
| `data-flash` | The outcome of the action that led to the page: `success`, `danger` or `info`. | `Components/TempDataAlerts` |
| `data-member-name` | The member's own name in a heading. | `Home/Dashboard` |
| `data-blocks` on a row, `data-block` on its cells | A row that becomes a stacked block on a phone, with cell roles `eyebrow`, `name`, `meta`, `people`, `fill`, `act` and `note`. The shared `_Table` partial marks a cell by class only, so its tables mark rows through `RowData("blocks", …)` and cells with the classes `block-eyebrow`, `block-name`, `block-meta` and `block-act`. | Shifts `_EventRotaRow`, `_BuildStrikeRotaRow`, `_BuildStrikeRotaTable`, `Shifts/Mine`, Calendar `_CalendarDayRows` (List and Team) |
| `data-source` | A calendar event, or each day's piece of a banner across days: the occurrence's `Source`, `Calendar` for the calendar's own events and the contributing section's name (`Events`, `Shifts`, `Workgroups`) for the others. | Calendar `Index`, `_CalendarDayRows` (List and Team), `Agenda` |
| `data-today` | Today's date in the month grid, in the viewer's time zone. | Calendar `Index` |
| `data-decorative` | An icon beside words that say the same, where no markup around it shows that the words are there (the words are a bare text node, or the icon sits beside them in a flex row). | Shifts `Mine` (the availability prompt) and `_DepartmentCoveragePieRow` (the tip), Users `ProfileCard/Default` and `_ProfileBoardInfo` (the notification badge) |

#### The ring

When a commitment succeeds, the thread circles the control that was used, ties a small
loop where it closes and unwinds. The ring needs proof of success, and draws nothing
without it:

- A control that updates in place (the instant shift toggle, a favourite) rings when its
  bow comes back tied tighter than before the click. A refusal leaves the bow as it was.
- A form post leaves the page. On submit the script remembers the key of a control whose
  bow was open. The next page rings the control with that key if the page shows a
  `data-flash="success"` message and no `danger` one, and that control's bow came out tied
  tighter than on the last page. An action that lands elsewhere, such as the onboarding
  steps, rings nothing.

#### Untying

Undoing a commitment unties its bow in place, before the control is gone:

- A form post (withdraw, leave, bail) lands on a page without the control. The bow starts
  to untie on submit, while the browser fetches that page, and the same bow on the next page
  starts untied. The script listens on the window, after the page's own handlers on the
  document, so a cancelled `data-confirm` dialog leaves the bow tied. It never prevents or
  delays the submission.
- A control that undoes in place (a favourite removed from My Schedule, a shift or favourite
  toggled off) is disabled by its script while the request runs. The bow of the control that
  was pressed unties then, and ties again if the control comes back enabled with the
  commitment still made. Controls the script disables alongside it keep their bows.
- A page restored from the back-forward cache ties its bows as its controls show them.

## What a palette does not reach

- Outgoing emails (`BrandedEmailTemplate`, `EmailInlineStyler`): mail clients ignore
  custom properties, so the colours are C# literals.
- The logo and favicon SVGs: loaded as images, out of reach of the page's CSS.
- With a script: the gate kiosk and the tour page. Neither layout loads `site.js` or
  renders `_PaletteScript`, so a palette reaches them through its stylesheet only.
- Colours in `.cshtml` `<style>` blocks, inline styles and inline chart scripts.
- Colours that carry data rather than brand: city-planning map layers (sound zones,
  draw handles, labels over satellite imagery) and per-team shift colours (`TeamPalette`).
