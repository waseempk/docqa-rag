from langchain.chat_models import init_chat_model

model = init_chat_model("openai:gpt-4o-mini", temperature=0)
reply = model.invoke("Say hello to a .NET developer in one sentence.")

print(reply.text)
print(reply.usage_metadata)