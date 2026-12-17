# Coworkee.Auth.OAuth

GitHub, Spotify, Discord and Apple sign-in for the Coworkee auth server (AspNet.Security.OAuth providers); the OpenID Connect providers are built in.

Part of [Coworkee](https://framework.coworkee.de/), a modular application framework for .NET 10, Blazor and Aspire. Add the package to an app with the auth server:

```bash
dotnet add package Coworkee.Auth.OAuth
```

Reference it in the project the api and the auth server share and depend on `CoworkeeAuthOAuthModule` in the module both load (in the template: the infrastructure module). Admins then add GitHub, Spotify, Discord and Apple providers on the page *Sign-in*, and code adds them with `AddGitHub`, `AddSpotify`, `AddDiscord` and `AddApple`.

## Documentation

- [Sign-in providers](https://framework.coworkee.de/security/sign-in-providers/)
