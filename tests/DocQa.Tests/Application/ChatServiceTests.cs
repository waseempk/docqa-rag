using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DocQa.Application.Services;
using DocQa.Tests.Fakes;
using Microsoft.Extensions.AI;

namespace DocQa.Tests.Application
{
    public class ChatServiceTests
    {
        [Fact]
        public async Task Sends_system_prompt_and_returns_the_reply()
        {
            var fake = new FakeChatClient("42");
            var service = new ChatService(fake);

            var answer = await service.AskAsync("What is the answer?");

            Assert.Equal("42", answer);
            Assert.Equal(ChatRole.System, fake.LastMessages[0].Role);
            Assert.Equal(ChatService.SystemPrompt, fake.LastMessages[0].Text);
            Assert.Equal("What is the answer?", fake.LastMessages[1].Text);
        }
    }
}
