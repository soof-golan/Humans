<!-- freshness:triggers
  src/Humans.Web/wwwroot/css/tokens.css
  src/Humans.Web/wwwroot/css/palettes/**
  src/Humans.Base/Views/Shared/_Palette.cshtml
-->
<!-- freshness:flag-on-change
  Which colours a palette file can and cannot change — review when tokens.css gains or renames colour tokens, or when a layout stops rendering the _Palette partial.
-->

# Deployment Palette

## Business Context

Every colour on the site comes from the `--h-*` custom properties in
`wwwroot/css/tokens.css`: parchment, aged ink and gold. Another organisation running
Humans wants its own colours without forking the stylesheets.

## How it works

`Branding:Palette` (environment variable `Branding__Palette`) names a stylesheet in
`src/Humans.Web/wwwroot/css/palettes/`. The `_Palette` partial in `Humans.Base` renders
a `<link>` to it, and every layout (`_Layout`, `_AdminLayout`, `_GateLayout`) includes
that partial right after `site.css`, so the palette file wins by source order.

- Unset, or a name with no shipped file, changes nothing.
- The name is restricted to lowercase letters, digits and hyphens and must match a file
  that ships in the build: the setting picks a reviewed stylesheet, it never carries CSS.
- The key shows on `/Debug/Configuration` under **Branding**.

## Writing a palette

A palette file is one `:root` block that restates tokens. `palettes/kiezburn.css` is the
worked example. It needs:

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

## What a palette does not reach

- Outgoing emails (`BrandedEmailTemplate`, `EmailInlineStyler`): mail clients ignore
  custom properties, so the colours are C# literals.
- The logo and favicon SVGs: loaded as images, out of reach of the page's CSS.
- The tour page until `_TourLayout` renders the `_Palette` partial after `tour.css`.
- Colours in `.cshtml` `<style>` blocks, inline styles and inline chart scripts.
- Colours that carry data rather than brand: city-planning map layers (sound zones,
  draw handles, labels over satellite imagery) and per-team shift colours (`TeamPalette`).
