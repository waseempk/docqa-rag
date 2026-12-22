using Microsoft.Extensions.AI;

namespace DocQa.Application.Services
{   

    public class ChatService(IChatClient chat)
    {
        public const string SystemPrompt = "You are a helpful assistant. Keep answers short.";

        public async Task<string> AskAsync(string question, CancellationToken ct = default)
        {
            var messages = new List<ChatMessage>
        {
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, question)
        };

            var response = await chat.GetResponseAsync(messages, cancellationToken: ct);
            return response.Text;
        }
    }
}
