using System.ComponentModel.DataAnnotations;

namespace DocQa.Api.Contracts;

public record ChatNameRequest([Required, StringLength(100)] string Name);
public record AddMemberRequest([Required, EmailAddress] string Email);

public record NewOwnerRequest([Required] string UserId);

/// <summary>A chat nobody can manage. Its documents and messages stay hidden from the admin.</summary>
public record StrandedChatDto(Guid Id, string Name, string Owner, IReadOnlyList<MemberDto> Members);

public record ChatSummary(Guid Id, string Name, bool IsOwner);
public record MemberDto(string Id, string Email, string DisplayName, bool IsOwner, bool CanOwn);
public record DocumentDto(Guid Id, string FileName, long Size, string Status, string? Error, int FigureCount);
public record ChatDetails(Guid Id, string Name, bool CanManage, IReadOnlyList<DocumentDto> Documents, IReadOnlyList<MemberDto> Members);
public record QuestionRequest([Required, StringLength(1000)] string Question);
public record MessageDto(bool FromUser, string Text, IReadOnlyList<DocQa.Application.Chats.Citation> Citations);
