# Bundled sign-in fonts

The account pages (auth server) and the Keycloak login theme offer these families (`SignInLook.Font`). The woff2 files are embedded in
`Coworkee.Theming.dll` and served by the auth server under `/auth-assets/fonts/`; nothing is loaded from a CDN. Every family is licensed under the
SIL Open Font License 1.1, the texts with each family's copyright line are in `LICENSES/`.

| Family | Package | Weights |
|---|---|---|
| Inter | `@fontsource-variable/inter@5.3.2` | 100-900 (variable) |
| Montserrat | `@fontsource-variable/montserrat@5.3.1` | 100-900 (variable) |
| Roboto | `@fontsource-variable/roboto@5.3.1` | 100-900 (variable) |
| Open Sans | `@fontsource-variable/open-sans@5.3.1` | 300-800 (variable) |
| Lato | `@fontsource/lato@5.3.1` | 400, 700 |
| Poppins | `@fontsource/poppins@5.3.1` | 400, 600 |
| Source Sans 3 | `@fontsource-variable/source-sans-3@5.3.2` | 200-900 (variable) |
| Nunito | `@fontsource-variable/nunito@5.3.1` | 200-1000 (variable) |

Subsets: latin, latin-ext, cyrillic, cyrillic-ext, greek and vietnamese where the family has them (normal style only). CJK, Arabic and Khmer fall back to
the system font. File names: `{family-slug}-{subset}-{weight}.woff2`, `variable` for variable fonts.

## Refresh

1. `npm pack` each package above (new version) into a scratch folder outside the repository and unpack it.
2. Copy `files/{slug}-{subset}-wght-normal.woff2` (variable) or `files/{slug}-{subset}-{weight}-normal.woff2` (static) of the listed subsets here under the
   names above, and each package's `LICENSE` to `LICENSES/{slug}.txt`.
3. Take the `font-weight` and `unicode-range` of each file from the package's `wght.css` (variable) or `{weight}.css` (static) into the table in
   `SignInFonts.cs`, and update the versions in this file.
4. Run `SignInFontsTests`.
