using System.ComponentModel.DataAnnotations;

namespace DocQa.Api.Contracts;

public record ChatNameRequest([Required, StringLength(100)] string Name);
public record AddMembersRequest([Required, MaxLength(100)] string[] UserIds);
public record AddDocumentsRequest([Required, MaxLength(50)] Guid[] DocumentIds);

public record NewOwnerRequest([Required] string UserId);

/// <summary>A chat nobody can manage. What is in it stays hidden from the admin.</summary>
public record StrandedChatDto(Guid Id, string Name, string Owner, IReadOnlyList<MemberDto> Members);

public record ChatSummary(Guid Id, string Name, bool IsOwner);
public record MemberDto(string Id, string Email, string DisplayName, bool IsOwner, bool CanOwn);
public record DocumentDto(Guid Id, string FileName, long Size, string Status, string? Error, int FigureCount);
/// <summary>A document in the shared repository.</summary>
public record LibraryDocumentDto(Guid Id, string FileName, long Size, string Status, string? Error, int FigureCount, string UploadedBy, int ChatCount, bool CanDelete);
public record PersonDto(string Id, string Email, string DisplayName);
public record ChatDetails(Guid Id, string Name, bool CanManage, IReadOnlyList<DocumentDto> Documents, IReadOnlyList<MemberDto> Members);
/// <summary>Without a ConversationId the question starts a new conversation.</summary>
public record QuestionRequest([Required, StringLength(1000)] string Question, Guid? ConversationId = null);
public record ConversationDto(Guid Id, string Name);
public record MessageDto(bool FromUser, string Text, IReadOnlyList<DocQa.Application.Chats.Citation> Citations);
