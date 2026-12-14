using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;

namespace Coworkee.Identity.Users.Fields;

// the definitions serve the whole installation: settings managers of the system tenant change them (checked in the handlers)

[NoPermissionRequired("Every user needs the definitions to edit his own profile.")]
public sealed record GetUserFields : IQuery<Result<IReadOnlyList<UserFieldDefinition>>>;

/// <summary>Every field with its defaults and the admin's changes, deleted ones included.</summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record GetUserFieldAdmin : IQuery<Result<IReadOnlyList<UserFieldAdminDto>>>;

/// <summary>Adds a field; its key is free among every field, deleted ones included.</summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record CreateUserField(UserFieldRequest Field) : ICommand<Result<UserFieldAdminDto>>;

/// <summary>
/// Changes a field. One added here: everything but key and type. A built-in or code field: only what may be overridden, each value stored only when it
/// differs from the code's.
/// </summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record UpdateUserField(string Key, UserFieldRequest Field) : ICommand<Result<UserFieldAdminDto>>;

/// <summary>Returns a built-in or code field to the values of the code.</summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record ResetUserField(string Key) : ICommand<Result>;

/// <summary>The fields in their new order (10, 20, ...).</summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record ReorderUserFields(IReadOnlyList<string> Keys) : ICommand<Result>;

/// <summary>Deletes a field added here: it disappears everywhere, its values stay and it can be restored.</summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record ArchiveUserField(string Key) : ICommand<Result>;

[RequiresPermission(SettingsPermissions.Manage)]
public sealed record RestoreUserField(string Key) : ICommand<Result>;

/// <summary>Removes the values of a deleted field from every user and then the field, which frees its key; returns how many users had a value.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record DeleteUserFieldValues(string Key) : ICommand<Result<int>>;
