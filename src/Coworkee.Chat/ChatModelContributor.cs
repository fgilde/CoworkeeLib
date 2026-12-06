using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Chat;

// texts, names and read marks stay out of the audit trail, so erasing a user's messages leaves no copy behind and reading writes no entries
internal sealed class ChatModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ChatConversation>(conversation =>
        {
            conversation.ToTable("ChatConversations", "cw");
            conversation.Property(c => c.Name).HasMaxLength(ChatLimits.NameLength).IsNotAudited();
            conversation.Property(c => c.DirectKey).HasMaxLength(80);
            conversation.Property(c => c.LastMessageAt).IsNotAudited();
            conversation.HasIndex(c => new { c.TenantId, c.DirectKey }).IsUnique();
            conversation.HasIndex(c => new { c.TenantId, c.GroupId }).IsUnique();
        });
        modelBuilder.Entity<ChatMember>(member =>
        {
            member.ToTable("ChatMembers", "cw");
            member.Property(m => m.LastReadAt).IsNotAudited();
            member.Property(m => m.HiddenAt).IsNotAudited();
            member.HasIndex(m => new { m.ConversationId, m.UserId }).IsUnique();
            member.HasIndex(m => new { m.TenantId, m.UserId });
        });
        modelBuilder.Entity<ChatMessage>(message =>
        {
            message.ToTable("ChatMessages", "cw");
            message.Property(m => m.Text).HasMaxLength(ChatLimits.TextLength).IsNotAudited();
            message.Property(m => m.Html).HasMaxLength(ChatLimits.HtmlLength).IsNotAudited();
            message.Property(m => m.ReadAt).IsNotAudited();
            message.HasIndex(m => new { m.ConversationId, m.SentAt });
            message.HasIndex(m => new { m.TenantId, m.FromUserId, m.ToUserId, m.SentAt });
        });
        // who joins and leaves a call is no change worth an audit entry; the call's message stays
        modelBuilder.Entity<ChatCall>(call =>
        {
            call.ToTable("ChatCalls", "cw");
            call.Metadata.IsNotAudited();
            call.HasIndex(c => c.ConversationId).IsUnique().HasFilter("\"EndedAt\" IS NULL");
            call.HasIndex(c => c.EndedAt);
        });
        modelBuilder.Entity<ChatCallParticipant>(participant =>
        {
            participant.ToTable("ChatCallParticipants", "cw");
            participant.Metadata.IsNotAudited();
            participant.Ignore(p => p.InCall);
            participant.HasIndex(p => new { p.CallId, p.UserId }).IsUnique();
            participant.HasIndex(p => new { p.TenantId, p.UserId });
        });
        modelBuilder.Entity<ChatReaction>(reaction =>
        {
            reaction.ToTable("ChatReactions", "cw");
            reaction.Metadata.IsNotAudited();
            reaction.Property(r => r.Emoji).HasMaxLength(ChatLimits.EmojiLength);
            reaction.HasIndex(r => new { r.MessageId, r.UserId, r.Emoji }).IsUnique();
        });
        modelBuilder.Entity<ChatAttachment>(attachment =>
        {
            attachment.ToTable("ChatAttachments", "cw");
            attachment.Property(a => a.Name).HasMaxLength(ChatLimits.NameLength).IsNotAudited();
            attachment.Property(a => a.ContentType).HasMaxLength(200);
            attachment.Property(a => a.BlobKey).HasMaxLength(512);
            attachment.Property(a => a.ThumbnailKey).HasMaxLength(520);
            attachment.HasIndex(a => a.MessageId);
            attachment.HasIndex(a => new { a.ConversationId, a.UploadedBy });
        });
    }
}
