"""Calls every tool once against the real API: create, read, update and delete a test book
and a test author, then checks that errors come back as readable messages.
Leaves the data as it was (everything it creates, it deletes).

  uv run crud_test.py
"""

import asyncio

from mcp import Client

from server import mcp

failures: list[str] = []


def check(label: str, condition: bool, detail: object = "") -> None:
    print(("  ok   " if condition else "  FAIL ") + label + (f"  ->  {detail}" if not condition else ""))
    if not condition:
        failures.append(label)


async def call(client: Client, tool: str, args: dict) -> tuple[bool, object]:
    result = await client.call_tool(tool, args)
    if result.is_error:
        return False, result.content[0].text
    return True, (result.structured_content or {}).get("data")


async def main() -> None:
    async with Client(mcp) as client:
        tools = sorted(t.name for t in (await client.list_tools()).tools)
        print(f"{len(tools)} tools: {', '.join(tools)}\n")

        print("books")
        ok, book = await call(client, "create_book", {"title": "MCP Test Book", "author": "Test Author MCP", "year": 2001})
        check("create_book", ok and book["id"] and book["genre"] is None, book)
        book_id = book["id"]
        ok, data = await call(client, "get_book", {"book_id": book_id})
        check("get_book", ok and data["title"] == "MCP Test Book", data)
        ok, data = await call(client, "search_books", {"author": "test author mcp"})
        check("search_books", ok and [b["id"] for b in data] == [book_id], data)
        ok, data = await call(client, "update_book", {"book_id": book_id, "title": "MCP Test Book 2", "author": "Test Author MCP", "year": 2002, "genre": "Test"})
        check("update_book", ok and data["year"] == 2002 and data["genre"] == "Test", data)
        ok, data = await call(client, "list_books", {"limit": 1000})
        check("list_books", ok and any(b["id"] == book_id for b in data), f"{len(data or [])} books")

        print("authors")
        ok, author = await call(client, "create_author", {"name": "Test Author MCP", "country": "MD", "birth_year": 1970})
        check("create_author", ok and author["birthYear"] == 1970, author)
        author_id = author["id"]
        ok, data = await call(client, "get_author", {"author_id": author_id})
        check("get_author", ok and data["name"] == "Test Author MCP", data)
        ok, data = await call(client, "list_authors", {"name": "author mcp"})
        check("list_authors", ok and [a["id"] for a in data] == [author_id], data)
        ok, data = await call(client, "get_author_books", {"author_id": author_id})
        check("get_author_books", ok and [b["id"] for b in data] == [book_id], data)
        ok, data = await call(client, "update_author", {"author_id": author_id, "name": "Test Author MCP", "country": "Moldova", "birth_year": 1970})
        check("update_author", ok and data["country"] == "Moldova", data)

        print("errors")
        ok, message = await call(client, "create_book", {"title": "Future", "author": "X", "year": 3000})
        check("create_book year 3000 -> readable 400", not ok and "rejected" in str(message), message)
        ok, message = await call(client, "get_book", {"book_id": "does-not-exist"})
        check("get_book unknown id -> readable 404", not ok and "Not found" in str(message), message)
        ok, message = await call(client, "create_book", {"title": "", "author": "X", "year": 2000})
        check("create_book empty title -> rejected before the API", not ok, message)

        print("cleanup")
        ok, _ = await call(client, "delete_book", {"book_id": book_id})
        check("delete_book", ok)
        ok, _ = await call(client, "delete_author", {"author_id": author_id})
        check("delete_author", ok)
        ok, _ = await call(client, "get_book", {"book_id": book_id})
        check("deleted book is gone", not ok)

    print("\nALL OK" if not failures else f"\n{len(failures)} FAILED: {', '.join(failures)}")


asyncio.run(main())
