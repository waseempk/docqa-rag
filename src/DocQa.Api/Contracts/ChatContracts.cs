using System.ComponentModel.DataAnnotations;

namespace DocQa.Api.Contracts;

public record ChatNameRequest([Required, StringLength(100)] string Name);
public record AddMemberRequest([Required, EmailAddress] string Email);

public record ChatSummary(Guid Id, string Name, bool IsOwner);
public record MemberDto(string Id, string Email, string DisplayName, bool IsOwner);
public record DocumentDto(Guid Id, string FileName, long Size, string Status, string? Error, int ChunkCount);
public record ChatDetails(Guid Id, string Name, bool CanManage, IReadOnlyList<DocumentDto> Documents, IReadOnlyList<MemberDto> Members);
public record QuestionRequest([Required, StringLength(1000)] string Question);
public record MessageDto(bool FromUser, string Text, IReadOnlyList<DocQa.Application.Chats.Citation> Citations);
