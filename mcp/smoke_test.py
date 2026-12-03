"""Starts server.py over stdio, like Claude Desktop does, lists its tools and calls them.

  uv run smoke_test.py

Checks the whole chain: MCP client -> MCP server (local) -> Library API in AWS.
"""

import asyncio
import json
import sys

from mcp import Client, StdioServerParameters


async def main() -> None:
    server = StdioServerParameters(command=sys.executable, args=["server.py"])
    async with Client(server) as client:
        print("protocol version:", client.protocol_version)

        tools = await client.list_tools()
        print(f"\n{len(tools.tools)} tools:")
        for tool in tools.tools:
            print(f"  - {tool.name}: {(tool.description or '').splitlines()[0]}")

        print("\nsearch_books(author='orwell'):")
        found = await client.call_tool("search_books", {"author": "orwell"})
        print(json.dumps(found.structured_content, indent=2, ensure_ascii=False))

        books = (found.structured_content or {}).get("data") or []
        if books:
            print(f"\nget_book('{books[0]['id']}'):")
            one = await client.call_tool("get_book", {"book_id": books[0]["id"]})
            print(json.dumps(one.structured_content, indent=2, ensure_ascii=False))

        print("\nget_book('does-not-exist')  (expected: an error the model can read):")
        missing = await client.call_tool("get_book", {"book_id": "does-not-exist"})
        print("is_error:", missing.is_error, "|", missing.content[0].text)


asyncio.run(main())
