# User fields

User fields are the data a user profile holds besides email and password: the built-in name, phone and address fields and any field of the app (company, job title, a country, a newsletter switch, a consent to the terms). One definition per field says what the registration asks, what users and administrators see, and which rules a value must meet. Fields come from the code of the app and from the admin page *Administration > Identity > User fields*; the server checks every value, whoever sends it.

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

The values of the app's fields live in one JSON column, `Users.Properties` (`null` while a user has none). The built-in fields keep their columns.

## Built-in fields

`firstName`, `lastName`, `phoneNumber`, `street`, `zipCode`, `city` and `country` are definitions too, with the labels, lengths (100, 100, 50, 200, 20, 100, 100) and messages of before. First and last name are asked at registration and may be left empty in the profile; the address fields are asked when `Registration:RequireAddress` is on, otherwise not. Administrators change their label, description, order, registration, step, profile access, column and claim; they cannot delete them or change their type. Only code switches `country` between `Text` and `Country` (same column), for apps that store ISO codes.

## Fields in code

Declare the fields where both hosts load them, the API and the auth server: in the template that is the infrastructure module. `AddUserFields` can be called several times.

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

Each type method adds a field (`Text`, `MultilineText`, `Number`, `Date`, `Boolean`, `Choice(key, label, values)`, `Choice<TEnum>` with the names and `[Display(Name)]`, `Country`, `Phone`, `Email`, `Url`, `Consent(key, label, link, version)`), `BuiltIn(key)` selects a built-in one; the modifiers that follow change the field added or selected last: `Label`, `Description`, `Order`, `Required`, `MaxLength`, `Range(min, max)`, `OnRegistration(step)`, `Profile(access)`, `AdminColumn`, `Claim`, `AskExistingUsers(bool)`, `Type`. A missing label comes from the key (`jobTitle` is *Job title*). App fields get order 100, 110, 120 and so on in the order of declaration. Labels and descriptions are text keys: put their translations into the app's language files; the auth server uses them when the app registers its texts where both hosts load them (`CoworkeeTextsModule`, see [Localization](../modules/localization.md)).

The app does not start with a declaration that breaks a rule, and the message names the key: keys are camelCase (`^[a-z][A-Za-z0-9]{1,49}$`), unique also against the built-ins and never a column of the users (`email`, `userName`, `roles`, `properties`, ...); a claim is not one of the token's own; `Min` is at most `Max`; a choice field has choices; a consent's version is at least 1.

An app that declares its fields on one host only misses them on the other: the admin page then does not list them, or the registration does not ask them.

## Registration and required

- `OnRegistration(step)` asks the field at registration: as required when the field is `Required()`, else as optional. Fields that are not on the registration are not asked there.
- `Required()` means the user cannot leave the field empty himself: the own profile cannot clear it, a required consent cannot be withdrawn and is asked again at sign-in (below). Administrators and imports are only held to the type and format rules, since they create users without the user's data.

## Steps and placement

A field is asked on the step *Account* (with email and password) or on the step *Personal data* (the default). On the account step, fields with an order below 0 come above email and password, the rest below: moving first and last name there puts the name first. The step *Personal data* is skipped when it shows nothing. A sign-up through a sign-in provider has no account step: its fields move to the step *Personal data* of the [completion](registration.md#completing-an-external-sign-up), which also opens when a required field is empty.

![The step Personal data with the app's fields, a country and the consents (layout Card)](../assets/screenshots/register-user-fields.webp){ .shot loading=lazy }

`Registration:NameEntry` (`Separate` by default, `Single`) asks for the name as two fields or as one field *Full name* (`autocomplete="name"`) at the place of the first name. The full name is split at the first blank: *Ada* is first name Ada without last name, *Ada van Dyk* is Ada and van Dyk. Administrators switch it on the page *Sign-in*, tab *Registration*.

![The step Account with Full name (layout Split)](../assets/screenshots/register-full-name.webp){ .shot loading=lazy }

## Profile and administration

`Profile(...)` says what users do with the field on their own profile (*Profile* tab): `Editable` (default), `ReadOnly` or `Hidden`. Hidden fields are not in the user's own profile, neither on the page nor in `GET /api/v1/identity/me`. Administrators always see and edit every field on the user page and in the dialog *New user*, under *More details*; consents they only see (*Accepted on ... (version 2)* or *Not accepted*). `AdminColumn()` adds a column to the user table; built-in fields show in their own columns.

![More details on the own profile; the loyalty number is read-only](../assets/screenshots/profile-user-fields.webp){ .shot loading=lazy }
![More details on the admin page of a user, with the state of each consent, dark](../assets/screenshots/user-detail-fields.webp){ .shot loading=lazy }

## Consents

A consent is a check box with a link: the part of the label in square brackets becomes the link to `Link` (an address of the app like `/terms` or an absolute `https` address); without brackets a link *Show text* follows. Only the user gives or withdraws a consent, at registration, on the profile or on the gate page; the server stores whether, when and in which version, and ignores dates and versions sent along. Requests of administrators that name a consent are refused.

A required consent is pending when the user has not accepted its current version. Raise the version when the text changes: at the next interactive sign-in the auth server shows the page `/Account/AcceptConsents` (*Please accept the updated terms*) before the app gets tokens; the user accepts or signs out. Refresh tokens and *Log in as* are not stopped. Each change of a consent is in the user's audit trail, which is the proof.

![The sign-in stops until the user accepts the updated terms (dark)](../assets/screenshots/accept-consents.webp){ .shot loading=lazy }

`AskExistingUsers(false)` asks a required consent only on the registration (and the completion of an external sign-up): users who signed up before, imported ones included, are not sent to the gate, also not after a raised version. The default `true` asks everyone. On the admin page it is the switch *Ask existing users* under *Always required*; administrators can change it also for a consent of the code.

![The switch Ask existing users in the dialog of a consent](../assets/screenshots/user-field-ask-existing-users.webp){ .shot loading=lazy }

```csharp
fields.Consent("termsAgreed", "I agree to the [terms of use].", link: "/terms").Required().OnRegistration().AskExistingUsers(false);
```

## The admin page

*Administration > Identity > User fields* (page key `user-fields`) is for the administrators of the system tenant with *Manage settings*; user fields apply to the whole installation. It lists every field in its order with chips for its source (built-in, code, here), registration, profile access, column, claim and *Changed here*. The order changes by dragging or with *Move up* and *Move down*. *Add user field* opens the dialog with the type tiles; its sections set the basics (label, key, description), the type's values (length, range, choices, link and version), registration, step, *Ask existing users* of a required consent, profile, column and claim. The key and the type are fixed once saved.

![The page User fields: built-in fields, fields of the code, one added here, one changed here](../assets/screenshots/user-fields-admin.webp){ .shot loading=lazy }
![The same page in dark mode](../assets/screenshots/user-fields-admin-dark.webp){ .shot loading=lazy }
![A choice field added on the page, with its choices](../assets/screenshots/user-field-dialog.webp){ .shot loading=lazy }

For fields of the code and built-in fields the dialog locks key, type and what the type allows; a dot marks what differs from the code. Only those differences are stored: a value equal to the code's stores nothing, and *Reset to the code's values* removes the row. Fields added on the page can be deleted: they are archived, disappear everywhere and keep their values; *Show deleted fields* lists them for *Restore*. *Delete stored values* removes the field's values from every user (after typing the key) and then the field, so the key is free again. The values are removed through the change tracker in batches, with audit and realtime messages, which takes long for very many users.

![A field of the code: locked parts and dots for what differs from the code](../assets/screenshots/user-field-dialog-code.webp){ .shot loading=lazy }

Changes reach every open page at once (realtime) and the auth server within 15 seconds, at once with Redis.

## Values in APIs, export and import

- `UserDto`, `UserDetailDto`, `ProfileDto`, `CreateUserRequest`, `UpdateUserRequest`, `UpdateProfileRequest` and `UserImportRow` carry `Properties` (`JsonObject`, keyed by field key). Only the keys sent change; `null` clears a value. Every request is checked against the definitions with the rules of its editor (registration, self, admin, import).
- `GET /api/v1/identity/user-fields` returns the active definitions to every signed-in user. The admin endpoints below it (`/admin`, `POST`, `PUT /{key}`, `PUT /order`, `DELETE /{key}/override`, `POST /{key}/archive`, `POST /{key}/restore`, `DELETE /{key}/values`) need *Manage settings* in the system tenant. The TypeScript client knows them.
- Exports and imports of users have one column per active field, named by its key (the user table's export uses the label). Numbers, dates and yes/no are typed cells, a country is its ISO code (the import also takes the name in English or the import language), a consent is `Accepted on 2026-12-13 10:15:30 UTC, version 2` or `Not accepted on ..., version 1`. An empty cell clears a value, but leaves a consent; a consent is only restored from that form, with a date that is not in the future and a known version, and the audit entry names the importing administrator. Archived fields are not exported. Sets of your own get such columns with `IODataDynamicColumns`.
- OData returns `Properties` as text; there is no filter or sort per field.

## Claims

`Claim("cost_center")` puts the value into the access and ID tokens: text as it is, numbers invariant, yes/no as `true`/`false`, a consent as `true` when accepted in its current version. An empty value adds no claim. Names are `^[a-z][a-z0-9_]{1,49}$` and none of the token's own (`sub`, `email`, `name`, `role`, `tenant`, `sid`, `scope`, `aud`, `iss`, `exp`, `iat`, `nbf`, `azp`, `amr`, `auth_time`, `nonce`, ...); two fields never share a claim.

!!! warning "Claims of editable fields"
    A field users may edit on their own profile (`Editable`, the default) puts a value of their choice into their tokens. Never authorize on such a claim; give the field `Profile(UserFieldProfile.ReadOnly)` or `Hidden` when an API or a policy reads it.

## Limits

- The values of one user are at most 16,384 characters of JSON (*The user fields hold too much data.*).
- Rules check only values that change: a stored value that no longer fits (a shorter length, a removed choice) never stops a save, it stays until it is edited.
- Fields are no template option; Keycloak's own registration asks none of them, the completion and the consent gate still apply.
