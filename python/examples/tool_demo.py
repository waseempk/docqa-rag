from langchain.tools import tool

from docqa.application import order_catalog


@tool
def get_order_status(order_id: str) -> str:
    """Gets the status of a customer order by its four-digit order number."""
    return order_catalog.get_status(order_id)


print(get_order_status.name)
print(get_order_status.description)
print(get_order_status.args)
print(get_order_status.invoke({"order_id": "1002"}))