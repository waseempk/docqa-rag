import re

_ORDERS = {
    "1001": "Shipped on 2026-12-10",
    "1002": "Processing, expected to ship in 2 days",
    "1003": "Delivered on 2026-12-05",
}


def get_status(order_id: str) -> str:
    if not re.fullmatch(r"[0-9]{4}", order_id):
        return "Invalid order number. It must be exactly four digits."
    return _ORDERS.get(order_id, "Order not found.")