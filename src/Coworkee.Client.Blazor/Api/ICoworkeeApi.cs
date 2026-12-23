using Coworkee.Contracts;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Notifications;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Theming;

namespace Coworkee.Client.Blazor.Api;

public interface ICoworkeeApi
{
    Task<BffUserDto> GetUserAsync(CancellationToken cancellationToken = default);

    Task<BffLogoutDto> LogoutAsync(CancellationToken cancellationToken = default);

    Task<SetupStatusDto> GetSetupStatusAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SetupCheckDto>> GetSetupChecksAsync(CancellationToken cancellationToken = default);

    Task SendPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<ProfileDto> GetMyProfileAsync(CancellationToken cancellationToken = default);

    Task<ProfileDto> UpdateMyProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sets the own profile picture (data URL) or removes it with null.</summary>
    Task<ProfileDto> SetMyAvatarAsync(string? dataUrl, CancellationToken cancellationToken = default);

    /// <summary>The own personal data as JSON, one section per module.</summary>
    Task<string> ExportMyPersonalDataAsync(CancellationToken cancellationToken = default);

    Task DeleteMyAccountAsync(string email, CancellationToken cancellationToken = default);

    Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserCardDto>> GetUserCardsAsync(IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    Task<UserDetailDto> GetUserDetailAsync(Guid userId, CancellationToken cancellationToken = default);

    Task UnlockUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Locks the user out until <paramref name="until"/> or for good, and ends the user's sessions at once.</summary>
    Task LockUserAsync(Guid userId, DateTimeOffset? until, CancellationToken cancellationToken = default);

    /// <summary>Ends all sessions of the user at once; the open clients of the user sign out.</summary>
    Task SignOutUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>A ticket to sign in as the user ("Log in as"); <c>bff/impersonate?ticket=...</c> redeems it within a minute.</summary>
    Task<ImpersonationTicketDto> StartImpersonationAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Mails a confirmation link to the new address; the current address stays until the link is opened.</summary>
    Task ChangeMyEmailAsync(ChangeEmailRequest request, CancellationToken cancellationToken = default);

    Task SetUserEmailAsync(Guid userId, SetUserEmailRequest request, CancellationToken cancellationToken = default);

    /// <summary>Invites the user by mail to choose a password.</summary>
    Task SendInvitationAsync(Guid userId, CancellationToken cancellationToken = default);

    Task SetUserPasswordAsync(Guid userId, SetPasswordRequest request, CancellationToken cancellationToken = default);

    Task ResetUserTwoFactorAsync(Guid userId, CancellationToken cancellationToken = default);

    Task ResetUserPasskeysAsync(Guid userId, CancellationToken cancellationToken = default);

    Task RemoveUserLoginAsync(Guid userId, UserLoginDto login, CancellationToken cancellationToken = default);

    Task SetUserGroupsAsync(Guid userId, IReadOnlyList<Guid> groupIds, CancellationToken cancellationToken = default);

    Task SetUserAvatarAsync(Guid userId, string? dataUrl, CancellationToken cancellationToken = default);

    Task<UserLanguageDto> GetUserLanguageAsync(Guid userId, CancellationToken cancellationToken = default);

    Task SetUserLanguageAsync(Guid userId, string? culture, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The user's permissions with their sources (roles, roles of his groups, group grants, direct grants) and his direct grants.</summary>
    Task<UserPermissionsDto> GetUserPermissionsAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<SetupResultDto> CompleteSetupAsync(CompleteSetupRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<string>> GetMyPermissionsAsync(CancellationToken cancellationToken = default);

    /// <summary>The own roles; with <paramref name="permission"/> each says whether it grants it.</summary>
    Task<MyRolesDto> GetMyRolesAsync(string? permission = null, CancellationToken cancellationToken = default);

    Task SetActiveRoleAsync(Guid? roleId, CancellationToken cancellationToken = default);

    /// <summary>The people of the own organisation with an open connection.</summary>
    Task<IReadOnlyList<Guid>> GetOnlineUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>The people of the own tenant who are online, with their status.</summary>
    Task<IReadOnlyList<Contracts.Realtime.PresenceDto>> GetPresenceAsync(CancellationToken cancellationToken = default);

    /// <summary>The statuses to choose from, the idle time for away and the own status.</summary>
    Task<Contracts.Realtime.UserStatusSetupDto> GetUserStatusAsync(CancellationToken cancellationToken = default);

    Task<Contracts.Realtime.UserStatusSetupDto> SetUserStatusAsync(Contracts.Realtime.SetUserStatusRequest request, CancellationToken cancellationToken = default);

    /// <summary>The windows of the user saw nobody for a while (true), or someone again.</summary>
    Task SetUserAwayAsync(bool away, CancellationToken cancellationToken = default);

    Task<PagedResult<UserDto>> GetUsersAsync(PageRequest page, CancellationToken cancellationToken = default);

    Task<UserDto> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default);

    Task UpdateUserAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default);

    Task SetUserRolesAsync(Guid id, IReadOnlyList<Guid> roleIds, CancellationToken cancellationToken = default);

    /// <summary>Gives the user one role; his other roles stay.</summary>
    Task AddUserRoleAsync(Guid id, Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>Takes one role from the user; his other roles stay.</summary>
    Task RemoveUserRoleAsync(Guid id, Guid roleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, IReadOnlyList<RoleRefDto>>> GetUsersRolesAsync(IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync(IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>How many users a selection reaches, resolved on the server with the caller's rights.</summary>
    Task<UserSelectionCountDto> CountUserSelectionAsync(UserSelection selection, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoleDto>> GetRolesAsync(CancellationToken cancellationToken = default);

    Task<Guid> CreateRoleAsync(RoleRequest request, CancellationToken cancellationToken = default);

    Task UpdateRoleAsync(Guid id, RoleRequest request, CancellationToken cancellationToken = default);

    Task DeleteRoleAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The users who have the role directly, a page at a time.</summary>
    Task<PagedResult<UserDto>> GetRoleUsersAsync(Guid roleId, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Copies or moves the users of a role into other roles; the number of users it took.</summary>
    Task<int> TransferRoleUsersAsync(Guid roleId, TransferRoleUsersRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PermissionGroupDto>> GetPermissionDefinitionsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomPermissionDto>> GetCustomPermissionsAsync(CancellationToken cancellationToken = default);

    Task CreateCustomPermissionAsync(CreateCustomPermissionRequest request, CancellationToken cancellationToken = default);

    Task UpdateCustomPermissionAsync(string name, UpdateCustomPermissionRequest request, CancellationToken cancellationToken = default);

    /// <summary>The roles, groups and users that lose the custom permission when it is deleted.</summary>
    Task<CustomPermissionUsageDto> GetCustomPermissionUsageAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes the custom permission with all its grants.</summary>
    Task DeleteCustomPermissionAsync(string name, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetGrantsAsync(PermissionProviderType providerType, Guid providerKey, CancellationToken cancellationToken = default);

    Task SetGrantsAsync(PermissionProviderType providerType, Guid providerKey, IReadOnlyList<string> names, CancellationToken cancellationToken = default);

    /// <summary>Grants one permission; the other grants stay.</summary>
    Task AddGrantAsync(PermissionProviderType providerType, Guid providerKey, string name, CancellationToken cancellationToken = default);

    /// <summary>Revokes one granted permission; the other grants stay.</summary>
    Task RemoveGrantAsync(PermissionProviderType providerType, Guid providerKey, string name, CancellationToken cancellationToken = default);

    Task<PagedResult<GroupDto>> GetGroupsAsync(PageRequest page, CancellationToken cancellationToken = default);

    Task<Guid> CreateGroupAsync(GroupRequest request, CancellationToken cancellationToken = default);

    Task UpdateGroupAsync(Guid id, GroupRequest request, CancellationToken cancellationToken = default);

    Task DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default);

    Task SetGroupMembersAsync(Guid id, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    Task SetGroupRolesAsync(Guid id, IReadOnlyList<Guid> roleIds, CancellationToken cancellationToken = default);

    /// <summary>The caller's own top groups under group-scoped administration (not moved, deleted or given roles by him); empty when tenant-wide.</summary>
    Task<IReadOnlyList<Guid>> GetLockedGroupIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>The direct children of a group ordered by name, the roots for <c>null</c>.</summary>
    Task<IReadOnlyList<GroupNodeDto>> GetGroupChildrenAsync(Guid? parentId, CancellationToken cancellationToken = default);

    /// <summary>The ids of all groups below a group (not the group itself) that the caller can access.</summary>
    Task<IReadOnlyList<Guid>> GetGroupSubtreeIdsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Groups whose name contains the text, with their ancestors, in tree order.</summary>
    Task<IReadOnlyList<GroupNodeDto>> SearchGroupTreeAsync(string search, CancellationToken cancellationToken = default);

    /// <summary>Moves a group with its subtree under another parent, to the roots for <c>null</c>.</summary>
    Task MoveGroupAsync(Guid id, Guid? parentId, CancellationToken cancellationToken = default);

    Task AddGroupMembersAsync(Guid id, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    Task RemoveGroupMembersAsync(Guid id, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>Moves all members of a group into another group.</summary>
    Task MoveGroupMembersAsync(Guid from, Guid to, CancellationToken cancellationToken = default);

    /// <summary>Makes exactly these users the owners of the group; users who are not members yet join it.</summary>
    Task SetGroupOwnersAsync(Guid id, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>The group new users join, null when the tenant has none.</summary>
    Task<Guid?> GetDefaultGroupIdAsync(CancellationToken cancellationToken = default);

    /// <summary>Makes a group the one new users join; null leaves the tenant without a default group.</summary>
    Task SetDefaultGroupAsync(Guid? groupId, CancellationToken cancellationToken = default);

    /// <summary>The groups the signed-in user may work in, with membership and selection.</summary>
    Task<IReadOnlyList<MyGroupDto>> GetMyGroupsAsync(CancellationToken cancellationToken = default);

    /// <summary>The ids of the signed-in user's memberships and all their ancestors.</summary>
    Task<IReadOnlyList<Guid>> GetMyGroupLineageAsync(CancellationToken cancellationToken = default);

    /// <summary>The groups listings narrow to; empty for all accessible ones.</summary>
    Task SelectGroupsAsync(IReadOnlyList<Guid> groupIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResourcePermissionDto>> GetResourcePermissionsAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken = default);

    Task<Guid> GrantResourcePermissionAsync(string resourceType, Guid resourceId, GrantResourcePermissionRequest request, CancellationToken cancellationToken = default);

    Task RevokeResourcePermissionAsync(string resourceType, Guid resourceId, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SettingGroupDto>> GetSettingDefinitionsAsync(bool userScope, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SettingValueDto>> GetSettingsAsync(SettingScope scope, CancellationToken cancellationToken = default);

    Task SetSettingsAsync(SettingScope scope, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MailTemplateSummaryDto>> GetMailTemplatesAsync(CancellationToken cancellationToken = default);

    Task<MailTemplateDto> GetMailTemplateAsync(string name, string culture, CancellationToken cancellationToken = default);

    Task CreateMailTemplateAsync(CreateMailTemplateRequest request, CancellationToken cancellationToken = default);

    Task DeleteMailTemplateAsync(string name, CancellationToken cancellationToken = default);

    Task SaveMailTemplateAsync(string name, string culture, SaveMailTemplateRequest request, CancellationToken cancellationToken = default);

    Task<MailTemplateLanguageAddedDto> AddMailTemplateLanguageAsync(string name, string culture, AddMailTemplateLanguageRequest request, CancellationToken cancellationToken = default);

    Task ResetMailTemplateAsync(string name, string culture, CancellationToken cancellationToken = default);

    Task<RenderedMailDto> PreviewMailTemplateAsync(string name, string culture, SaveMailTemplateRequest request, CancellationToken cancellationToken = default);

    Task SendTestMailAsync(string name, string culture, CancellationToken cancellationToken = default);

    /// <summary>The recipients of a send for real and the mail of the one at <paramref name="index"/> (in send order).</summary>
    Task<MailTemplateSendPreviewDto> PreviewMailTemplateSendAsync(string name, SendMailTemplateRequest request, int index = 0, CancellationToken cancellationToken = default);

    /// <summary>Sends the template for real, one mail per recipient; returns how many were queued.</summary>
    Task<int> SendMailTemplateAsync(string name, SendMailTemplateRequest request, CancellationToken cancellationToken = default);

    /// <summary>The saved states of a template language, newest first.</summary>
    Task<IReadOnlyList<MailTemplateVersionDto>> GetMailTemplateHistoryAsync(string name, string culture, CancellationToken cancellationToken = default);

    Task<PagedResult<OutgoingMailDto>> GetOutgoingMailsAsync(PageRequest page, OutgoingMailStatus? status, CancellationToken cancellationToken = default);

    /// <summary>Subject and body of a logged mail as it went (or would have gone) to the recipient.</summary>
    Task<RenderedMailDto> GetOutgoingMailAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Sends failed mails again (only failed ones); returns how many were queued.</summary>
    Task<int> RetryOutgoingMailsAsync(RetryOutgoingMailsRequest request, CancellationToken cancellationToken = default);

    Task<RecipientPreviewDto> PreviewRecipientsAsync(RecipientSourceDto source, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RecipientListDto>> GetRecipientListsAsync(CancellationToken cancellationToken = default);

    Task<RecipientListDto> SaveRecipientListAsync(SaveRecipientListRequest request, CancellationToken cancellationToken = default);

    Task UpdateRecipientListAsync(Guid id, SaveRecipientListRequest request, CancellationToken cancellationToken = default);

    Task DeleteRecipientListAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MailCampaignDto>> GetMailCampaignsAsync(CancellationToken cancellationToken = default);

    Task<MailCampaignDto> GetMailCampaignAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates the campaign, or changes a draft when <paramref name="id"/> is set.</summary>
    Task<MailCampaignDto> SaveMailCampaignAsync(Guid? id, SaveMailCampaignRequest request, CancellationToken cancellationToken = default);

    Task DeleteMailCampaignAsync(Guid id, CancellationToken cancellationToken = default);

    Task SendMailCampaignTestAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Starts the campaign at <paramref name="at"/>, now when <c>null</c>.</summary>
    Task<MailCampaignDto> ScheduleMailCampaignAsync(Guid id, DateTimeOffset? at, CancellationToken cancellationToken = default);

    Task CancelMailCampaignAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, string?>> GetClientSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>The API docs this visitor may read; fails (404) while they are off, 401/403 while he may not.</summary>
    Task<Contracts.ApiDocs.ApiDocsDto> GetApiDocsAsync(CancellationToken cancellationToken = default);

    /// <summary>Where the widgets are served, their manifest and the OData sets; null (404) without the widgets server module.</summary>
    Task<Contracts.Widgets.WidgetsInfoDto?> GetWidgetsAsync(CancellationToken cancellationToken = default);

    /// <summary>The SDK languages of the developer portal with how to install and call them for API <paramref name="version"/>; fails (404) without the portal.</summary>
    Task<Contracts.ApiDocs.DeveloperSdksDto> GetDeveloperSdksAsync(int version, CancellationToken cancellationToken = default);

    /// <summary>The SDK zip of <paramref name="language"/> for API <paramref name="version"/>, generated on the server (may take a while the first time).</summary>
    Task<byte[]> GetSdkAsync(string language, int version, CancellationToken cancellationToken = default);

    Task<ThemeDto> GetCurrentThemeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThemeDto>> GetThemesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AppConfigurationDto>> GetAppConfigurationsAsync(CancellationToken cancellationToken = default);

    Task<AppConfigurationValuesDto> GetAppConfigurationAsync(string section, CancellationToken cancellationToken = default);

    Task<AppConfigurationValuesDto> SaveAppConfigurationAsync(string section, System.Text.Json.JsonElement values, CancellationToken cancellationToken = default);

    Task<AppConfigurationValuesDto> ResetAppConfigurationAsync(string section, CancellationToken cancellationToken = default);

    /// <summary>The services of the app (Coworkee:Services) with the status the server sees.</summary>
    Task<ServiceDirectoryResult> GetServicesAsync(CancellationToken cancellationToken = default);

    /// <summary>The status of the installation (system organisation only): versions, database, jobs, mail and what the modules add.</summary>
    Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Retries or deletes what a status section shows as failed, one problem by its key or all; the number of items it changed.</summary>
    Task<int> RunSystemStatusActionAsync(SystemStatusActionRequest request, CancellationToken cancellationToken = default);

    /// <summary>The themes that ship with the app; answers before setup.</summary>
    Task<IReadOnlyList<ThemeDto>> GetBuiltInThemesAsync(CancellationToken cancellationToken = default);

    Task<ThemeDto> CreateThemeAsync(ThemeRequest request, CancellationToken cancellationToken = default);

    Task<ThemeDto> UpdateThemeAsync(Guid id, ThemeRequest request, CancellationToken cancellationToken = default);

    Task DeleteThemeAsync(Guid id, CancellationToken cancellationToken = default);

    Task SetDefaultThemeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Gives a built-in theme its original look back in the organisation.</summary>
    Task ResetThemeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Whether the users of the organisation may choose the theme, a built-in one too.</summary>
    Task SetThemePublishedAsync(Guid id, bool published, CancellationToken cancellationToken = default);

    /// <summary>The Keycloak login theme the API keeps in the app's design.</summary>
    Task<KeycloakThemeStatusDto> GetKeycloakThemeStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the Keycloak login theme now.</summary>
    Task<KeycloakThemeStatusDto> ApplyKeycloakThemeAsync(CancellationToken cancellationToken = default);

    /// <summary>The sign-in templates the app registered in code (AddSignInTemplate), for the design editor.</summary>
    Task<IReadOnlyList<SignInTemplateDto>> GetSignInTemplatesAsync(CancellationToken cancellationToken = default);

    Task<PagedResult<AuditEntryDto>> GetAuditAsync(AuditQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EntityVersionDto>> GetVersionsAsync(string type, Guid id, CancellationToken cancellationToken = default);

    Task<EntityVersionDetailDto> GetVersionAsync(string type, Guid id, int revision, CancellationToken cancellationToken = default);

    Task RestoreVersionAsync(string type, Guid id, int revision, CancellationToken cancellationToken = default);

    Task<UnreadCountDto> GetUnreadNotificationCountAsync(CancellationToken cancellationToken = default);

    Task<PagedResult<NotificationDto>> GetNotificationsAsync(bool unreadOnly, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>The inbox filtered by category, open or done, unread and text (<see cref="NotificationFilter.Search"/>).</summary>
    Task<PagedResult<NotificationDto>> GetNotificationsAsync(NotificationFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    Task<NotificationCountsDto> GetNotificationCountsAsync(CancellationToken cancellationToken = default);

    /// <summary>Done also marks read; not done brings it back into the open inbox.</summary>
    Task MarkNotificationDoneAsync(Guid id, bool done, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NotificationPreferenceDto>> GetNotificationPreferencesAsync(CancellationToken cancellationToken = default);

    Task<NotificationPreferenceDto> SaveNotificationPreferenceAsync(string type, SaveNotificationPreferenceRequest preference, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FollowDto>> GetFollowsAsync(CancellationToken cancellationToken = default);

    Task<FollowStateDto> GetFollowStateAsync(string entityType, Guid entityId, CancellationToken cancellationToken = default);

    Task<FollowStateDto> FollowAsync(string entityType, Guid entityId, string? title = null, CancellationToken cancellationToken = default);

    Task<FollowStateDto> UnfollowAsync(string entityType, Guid entityId, CancellationToken cancellationToken = default);

    Task MarkNotificationReadAsync(Guid id, CancellationToken cancellationToken = default);

    Task MarkAllNotificationsReadAsync(CancellationToken cancellationToken = default);

    Task MarkNotificationUnreadAsync(Guid id, CancellationToken cancellationToken = default);

    Task DeleteNotificationAsync(Guid id, CancellationToken cancellationToken = default);

    Task DeleteAllNotificationsAsync(CancellationToken cancellationToken = default);

    /// <summary>A notification for the users of a selection (Notifications.Send).</summary>
    Task SendNotificationAsync(SendNotificationRequest request, CancellationToken cancellationToken = default);

    Task<PushSettingsDto> GetPushSettingsAsync(CancellationToken cancellationToken = default);

    Task<PushDeviceDto> SavePushSubscriptionAsync(PushSubscriptionRequest subscription, CancellationToken cancellationToken = default);

    Task DeletePushSubscriptionAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The data filters of the layers the caller may manage, narrowed by set, layer and the group or role.</summary>
    Task<IReadOnlyList<DataFilterDto>> GetDataFiltersAsync(string? entitySet = null, DataFilterLayer? layer = null, Guid? layerKey = null, CancellationToken cancellationToken = default);

    /// <summary>Saves a filter; the server refuses one that does not parse against the set (<see cref="ApiException"/> names the problem).</summary>
    Task<DataFilterDto> SaveDataFilterAsync(SaveDataFilterRequest request, CancellationToken cancellationToken = default);

    Task DeleteDataFilterAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The entity sets a filter can be written for.</summary>
    Task<IReadOnlyList<string>> GetDataFilterSetsAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether data filters of <paramref name="entitySet"/> do not apply to the user (an administrator), who may ask for them anyway (<see cref="Data.DataFilterSwitch"/>).</summary>
    Task<DataFilterExemptionDto> GetDataFilterExemptionAsync(string entitySet, CancellationToken cancellationToken = default) => Task.FromResult(new DataFilterExemptionDto(false));

    /// <summary>The fields a filter on the set may name; <paramref name="paths"/> through more navigations (as a stored filter names them) are added with their types.</summary>
    Task<IReadOnlyList<DataFilterFieldDto>> GetDataFilterFieldsAsync(string entitySet, IReadOnlyCollection<string>? paths = null, CancellationToken cancellationToken = default);

    /// <summary>How many rows of the set the editor sees and how many of them pass the draft filter (nothing is stored).</summary>
    Task<DataFilterPreviewDto> PreviewDataFilterAsync(PreviewDataFilterRequest request, CancellationToken cancellationToken = default);

    /// <summary>Per entity set: filters of the administrator's layer and whether it is linked.</summary>
    Task<DataFilterOverviewDto> GetDataFilterOverviewAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DataFilterLinkDto>> GetDataFilterLinksAsync(CancellationToken cancellationToken = default);

    Task<DataFilterLinkDto> SaveDataFilterLinkAsync(SaveDataFilterLinkRequest request, CancellationToken cancellationToken = default);

    Task DeleteDataFilterLinkAsync(Guid id, CancellationToken cancellationToken = default);
}
