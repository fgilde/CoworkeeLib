# User fields

User fields are the data a user profile holds besides email and password. They include the built-in name, phone and address fields and any field of the app (company, job title, a country, a newsletter switch, a consent to the terms). There is one definition per field. It says what the registration asks, what users and administrators see, and which rules a value must meet. Fields come from the code of the app and from the admin page *Administration > Identity > User fields*. The server checks every value, whoever sends it.

## Types

| Type | Input | Stored as |
|---|---|---|
| `Text` | one line (max. length 200 unless set) | `"Acme Ltd"` |
| `MultilineText` | several lines (2000) | `"First line\nSecond line"` |
| `Number` | number, optional `Min`/`Max` | `42.5` |
| `Date` | date picker | `"2026-12-13"` |
| `Boolean` | switch | `true` |
| `Choice` | one of the `Choices` (value and label) | `"sales"` (the value) |
| `Country` | searchable list with flags | `"DE"` (ISO 3166-1 alpha-2) |
| `Phone` | phone field (50): digits, blanks and `+ ( ) - / .` | `"+49 30 1234567"` |
| `Email` | email field (256) | `"billing@example.com"` |
| `Url` | address with `http://` or `https://` (500) | `"https://example.com"` |
| `Consent` | check box with a link to the text | `{"accepted": true, "at": "2026-12-13T10:15:30Z", "version": 2}` |

The values of the app's fields are stored in one JSON column, `Users.Properties` (`null` while a user has none). The built-in fields keep their columns.

## Built-in fields

`firstName`, `lastName`, `phoneNumber`, `street`, `zipCode`, `city` and `country` are definitions too, with the same labels, lengths (100, 100, 50, 200, 20, 100, 100) and messages as before. The registration asks for first and last name, but they may be left empty in the profile. It asks for the address fields only when `Registration:RequireAddress` is on.

Administrators can change the label, description, order, registration, step, profile access, column and claim of these fields. They cannot delete them or change their type. Only code can switch `country` between `Text` and `Country` (same column), for apps that store ISO codes.

## Fields in code

Declare the fields in a place that both hosts load, the API and the auth server. In the template that is the infrastructure module. `AddUserFields` can be called several times.

```csharp
services.AddUserFields(fields => fields
    .BuiltIn("firstName").OnRegistration(UserFieldStep.Account)
    .BuiltIn("lastName").OnRegistration(UserFieldStep.Account)
    .Text("company", "Company").MaxLength(100).OnRegistration()
    .Text("jobTitle", "Job title").MaxLength(100).OnRegistration()
    .BuiltIn("country").Type(UserFieldType.Country).OnRegistration().Order(125)
    .BuiltIn("phoneNumber").OnRegistration().Order(126)
    .Choice<Department>("department").Profile(UserFieldProfile.ReadOnly).AdminColumn()
    .Consent("termsAgreed", "I agree to the [terms of use].", link: "/terms", version: 1).Required().OnRegistration()
    .Consent("marketingOpt", "I agree to receive marketing communication.").OnRegistration()
    .Text("costCenter").Profile(UserFieldProfile.Hidden).Claim("cost_center"));
```

```json
"Coworkee": { "Registration": { "NameEntry": "Single" } }
```

These methods define a field:

- Each type method adds a field: `Text`, `MultilineText`, `Number`, `Date`, `Boolean`, `Choice(key, label, values)`, `Choice<TEnum>` with the names and `[Display(Name)]`, `Country`, `Phone`, `Email`, `Url`, `Consent(key, label, link, version)`.
- `BuiltIn(key)` selects a built-in field.
- The modifiers that follow change the field added or selected last: `Label`, `Description`, `Order`, `Required`, `MaxLength`, `Range(min, max)`, `OnRegistration(step)`, `Profile(access)`, `AdminColumn`, `Claim`, `AskExistingUsers(bool)`, `Type`.

If you set no label, it is made from the key (`jobTitle` becomes *Job title*). App fields get order 100, 110, 120 and so on in the order of declaration. Labels and descriptions are text keys, so put their translations into the app's language files. The auth server uses them when the app registers its texts where both hosts load them (`CoworkeeTextsModule`, see [Localization](../modules/localization.md)).

If a declaration breaks a rule, the app does not start, and the message names the key. The rules are:

- Keys are camelCase (`^[a-z][A-Za-z0-9]{1,49}$`), unique also against the built-ins and never a column of the users (`email`, `userName`, `roles`, `properties`, ...).
- A claim is not one of the token's own.
- `Min` is at most `Max`.
- A choice field has choices.
- A consent's version is at least 1.

If an app declares its fields on one host only, they are missing on the other: either the admin page does not list them, or the registration does not ask for them.

## Registration and required fields

- `OnRegistration(step)` makes the registration ask for the field, as required when the field is `Required()`, otherwise as optional. It does not ask for any other fields.
- `Required()` means that users cannot leave the field empty themselves. They cannot clear it in their own profile. A required consent cannot be withdrawn and is asked again at sign-in (see [Consents](#consents)). For administrators and imports only the type and format rules apply, since they create users without the user's data.

## Steps and placement

A field is asked on the step *Account* (with email and password) or on the step *Personal data* (the default). On the account step, fields with an order below 0 come above email and password, the rest below. So if you move first and last name there with such an order, the name comes first. The step *Personal data* is skipped when it has nothing to show.

A sign-up through a sign-in provider has no account step. Its fields move to the step *Personal data* of the [completion](registration.md#completing-an-external-sign-up), which also opens when a required field is empty.

![The step Personal data with the app's fields, a country and the consents (layout Card)](../assets/screenshots/register-user-fields.webp){ .shot loading=lazy }

`Registration:NameEntry` (`Separate` by default, `Single`) asks for the name as two fields or as one field *Full name* (`autocomplete="name"`) in the position of the first name. The full name is split at the first blank: *Ada* becomes the first name Ada without a last name, *Ada van Dyk* becomes Ada and van Dyk. Administrators switch it on the page *Sign-in*, tab *Registration*.

![The step Account with Full name (layout Split)](../assets/screenshots/register-full-name.webp){ .shot loading=lazy }

## Profile and administration

`Profile(...)` says what users can do with the field on their own profile (*Profile* tab): `Editable` (default), `ReadOnly` or `Hidden`. Hidden fields are left out of the user's own profile, both on the page and in `GET /api/v1/identity/me`.

Administrators always see and edit every field on the user page and in the dialog *New user*, under *More details*. Consents are the exception: they only see them (*Accepted on ... (version 2)* or *Not accepted*). `AdminColumn()` adds a column to the user table; built-in fields show in their own columns.

![More details on the own profile; the loyalty number is read-only](../assets/screenshots/profile-user-fields.webp){ .shot loading=lazy }
![More details on the admin page of a user, with the state of each consent, dark](../assets/screenshots/user-detail-fields.webp){ .shot loading=lazy }

## Consents

A consent is a check box with a link: the part of the label in square brackets becomes the link to `Link` (an address of the app like `/terms` or an absolute `https` address); without brackets a link *Show text* follows. Only the user can give or withdraw a consent: at registration, on the profile or on the gate page (see below). The server stores whether, when and in which version the user accepted, and ignores dates and versions sent along. Requests of administrators that contain a consent are refused.

A required consent is pending while the user has not accepted its current version. Raise the version when the text changes. At the next interactive sign-in the auth server then shows the page `/Account/AcceptConsents` (*Please accept the updated terms*) before the app gets tokens, and the user either accepts or signs out. Refresh tokens and *Log in as* are not stopped. Each change of a consent is recorded in the user's audit trail, which serves as the proof.

![The sign-in stops until the user accepts the updated terms (dark)](../assets/screenshots/accept-consents.webp){ .shot loading=lazy }

With `AskExistingUsers(false)` a required consent is only asked at registration (and when an external sign-up is completed). Users who signed up before, including imported ones, are not sent to the gate page, not even after the version was raised. The default `true` asks everyone. On the admin page this is the switch *Ask existing users* under *Always required*; administrators can also change it for a consent from the code.

![The switch Ask existing users in the dialog of a consent](../assets/screenshots/user-field-ask-existing-users.webp){ .shot loading=lazy }

```csharp
fields.Consent("termsAgreed", "I agree to the [terms of use].", link: "/terms").Required().OnRegistration().AskExistingUsers(false);
```

## The admin page

*Administration > Identity > User fields* (page key `user-fields`) is for the administrators of the system tenant with *Manage settings*, because user fields apply to the whole installation. It lists every field in its order with chips for its source (built-in, code, here), registration, profile access, column, claim and *Changed here*. You change the order by dragging or with *Move up* and *Move down*.

*Add user field* opens the dialog with the type tiles. In its sections you set the basics (label, key, description), the type's values (length, range, choices, link and version), registration, step, *Ask existing users* of a required consent, profile, column and claim. The key and the type are fixed once saved.

![The page User fields: built-in fields, fields of the code, one added here, one changed here](../assets/screenshots/user-fields-admin.webp){ .shot loading=lazy }
![The same page in dark mode](../assets/screenshots/user-fields-admin-dark.webp){ .shot loading=lazy }
![A choice field added on the page, with its choices](../assets/screenshots/user-field-dialog.webp){ .shot loading=lazy }

For fields from the code and built-in fields the dialog locks the key, the type and what the type allows, and a dot marks what differs from the code. Only those differences are stored: a value equal to the one in the code stores nothing, and *Reset to the code's values* removes the row.

Fields added on the page can be deleted. They are then archived: they disappear everywhere but keep their values, and *Show deleted fields* lists them for *Restore*. *Delete stored values* removes the field's values from every user (after you type the key) and then the field, so the key is free again. The values are removed in batches through the change tracker, with audit and realtime messages, which takes a long time with very many users.

![A field of the code: locked parts and dots for what differs from the code](../assets/screenshots/user-field-dialog-code.webp){ .shot loading=lazy }

Changes reach every open page at once (realtime) and the auth server within 15 seconds, at once with Redis.

## Values in APIs, export and import

- `UserDto`, `UserDetailDto`, `ProfileDto`, `CreateUserRequest`, `UpdateUserRequest`, `UpdateProfileRequest` and `UserImportRow` contain `Properties` (`JsonObject`, keyed by field key). Only the keys you send are changed; `null` clears a value. Every request is checked against the definitions with the rules of its editor (registration, self, admin, import).
- `GET /api/v1/identity/user-fields` returns the active definitions to every signed-in user. The admin endpoints below it (`/admin`, `POST`, `PUT /{key}`, `PUT /order`, `DELETE /{key}/override`, `POST /{key}/archive`, `POST /{key}/restore`, `DELETE /{key}/values`) need *Manage settings* in the system tenant. The TypeScript client knows them.
- Exports and imports of users have one column per active field, named by its key (the export of the user table uses the label). Archived fields are not exported.
    - Numbers, dates and yes/no are typed cells. A country is its ISO code (the import also accepts the name in English or in the import language). A consent is `Accepted on 2026-12-13 10:15:30 UTC, version 2` or `Not accepted on ..., version 1`.
    - An empty cell clears a value, but leaves a consent as it is. A consent is only restored from the form above, with a date that is not in the future and a known version, and the audit entry names the importing administrator.
    - Your own data sets get such columns with `IODataDynamicColumns`.
- OData returns `Properties` as text; you cannot filter or sort by a single field.

## Claims

`Claim("cost_center")` puts the value into the access and ID tokens: text as it is, numbers in invariant format, yes/no as `true`/`false`, a consent as `true` when accepted in its current version. An empty value adds no claim. Names must match `^[a-z][a-z0-9_]{1,49}$` and must not be one of the token's own (`sub`, `email`, `name`, `role`, `tenant`, `sid`, `scope`, `aud`, `iss`, `exp`, `iat`, `nbf`, `azp`, `amr`, `auth_time`, `nonce`, ...). Two fields can never share a claim.

!!! warning "Claims of editable fields"
    A field that users may edit on their own profile (`Editable`, the default) puts a value of their choice into their tokens. Never base authorization on such a claim. Give the field `Profile(UserFieldProfile.ReadOnly)` or `Hidden` when an API or a policy reads it.

## Limits

- The values of one user can be at most 16,384 characters of JSON (*The user fields hold too much data.*).
- Rules are only checked for values that change. A stored value that no longer fits (a shorter length, a removed choice) never blocks a save; it stays until it is edited.
- There is no template option for user fields. Keycloak's own registration asks for none of them; the completion and the consent gate still apply.
