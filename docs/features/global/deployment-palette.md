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
  The semantic tokens (`--h-text`, `--h-bg`, `--h-accent`, …) follow by themselves;
- the `--h-shadow*` values, which bake the ink colour into an `rgba()`;
- the `--bs-*-rgb` triplets and `--bs-focus-ring-color` that `site.css` spells out as
  literals mirroring the tokens.

`--h-gold-dark` carries white button text and `--h-sepia` is body-size secondary text:
keep both at 4.5:1 contrast or better against what they sit on.

## What a palette does not reach

Colours written as literals rather than tokens stay as they are: outgoing emails
(`BrandedEmailTemplate`, `EmailInlineStyler`), the logo and favicon SVGs, the gate kiosk
and tour stylesheets, the agent widget, the city-planning map layers, and the handful of
hover shades and `rgba()` golds still literal in `site.css`.
