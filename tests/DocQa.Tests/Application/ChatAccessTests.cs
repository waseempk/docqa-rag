using DocQa.Application.Chats;
using DocQa.Infrastructure.Chats;

namespace DocQa.Tests.Application;

public class ChatAccessTests
{
    [Fact]
    public void A_non_member_cannot_view_even_as_owner_id() =>
        Assert.False(ChatAccess.CanView(ChatAccess.RoleOf("u1", "u1", isMember: false)));

    [Theory]
    [InlineData(ChatRole.Owner, true, true)]
    [InlineData(ChatRole.Owner, false, false)]
    [InlineData(ChatRole.Member, true, false)]
    [InlineData(ChatRole.None, true, false)]
    public void Only_an_owner_who_may_create_chats_can_manage(ChatRole role, bool canCreate, bool expected) =>
        Assert.Equal(expected, ChatAccess.CanManage(role, canCreate));

    [Fact]
    public void Text_files_are_read_and_other_types_are_rejected()
    {
        var extractor = new TextExtractor();

        var page = Assert.Single(extractor.Extract("a.txt", "hello"u8.ToArray()));
        Assert.Equal("hello", page.Text);
        Assert.Null(page.Page);
        Assert.False(extractor.Supports("a.exe"));
    }
}
