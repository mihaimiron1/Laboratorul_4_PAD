"""MCP server for the Library app (Lab 4 PAD).

Runs locally over stdio; every tool calls the Library API in AWS through api_client.call_api.

The AI model never sees this code. It chooses a tool only from:
  - the tool name,
  - the docstring (the description),
  - the parameters: their types and their Field descriptions.
So the descriptions decide whether the agent picks the right tool with the right arguments.
The data itself is read and written by the API (C#) in DynamoDB; each tool only turns the
model's choice into one HTTP request.

Run:
  uv run server.py            (stdio, the way Claude Desktop starts it)
  uv run mcp dev server.py    (MCP Inspector in the browser, to call tools by hand)
"""

import logging
from typing import Annotated, Any

from mcp.server import MCPServer
from mcp.types import ToolAnnotations
from pydantic import Field

from api_client import call_api

# Logs go to stderr (stdout is the MCP channel); keep only warnings from the HTTP client.
logging.getLogger("httpx").setLevel(logging.WARNING)

mcp = MCPServer(
    "library",
    instructions=(
        "Access to a library of books and authors stored in a cloud application (AWS). "
        "Use these tools to look up, add, change or delete books and authors. "
        "Books store the author's name as text; authors are a separate list with their own ids. "
        "Each result also says which server instance answered (served_by) and whether "
        "the answer came from the cache (cache: HIT) or the database (cache: MISS)."
    ),
)

# Annotations tell the host what a tool does to data, so it can ask the user before risky calls.
READ_ONLY = ToolAnnotations(readOnlyHint=True, openWorldHint=True)
CREATE = ToolAnnotations(readOnlyHint=False, destructiveHint=False, idempotentHint=False, openWorldHint=True)
UPDATE = ToolAnnotations(readOnlyHint=False, destructiveHint=True, idempotentHint=True, openWorldHint=True)
DELETE = ToolAnnotations(readOnlyHint=False, destructiveHint=True, idempotentHint=True, openWorldHint=True)

# Shared parameter types, so books and authors describe their fields the same way everywhere.
BookId = Annotated[str, Field(description="The book's id (a UUID), as returned by search_books, list_books or create_book.")]
AuthorId = Annotated[str, Field(description="The author's id (a UUID), as returned by list_authors or create_author.")]
Title = Annotated[str, Field(min_length=1, max_length=200, description="The book's title, 1-200 characters, e.g. 'Animal Farm'.")]
AuthorName = Annotated[str, Field(min_length=1, description="The author's full name, e.g. 'George Orwell'.")]
PublicationYear = Annotated[int, Field(ge=1, description="Publication year, e.g. 1945. Must not be in the future.")]
Genre = Annotated[str | None, Field(description="Genre, e.g. 'Dystopia' or 'Fantasy'. Leave empty if the user did not say it; do not guess.")]


# ================================================================ books


@mcp.tool(annotations=READ_ONLY)
async def list_books(
    limit: Annotated[int, Field(ge=1, le=1000, description="Maximum number of books to return (1-1000).")] = 100,
) -> dict[str, Any]:
    """List all books in the library, ordered by publication year and then title.

    Use this when the user wants to see the whole collection or browse it, e.g.
    "what books does the library have?", "show me all books".
    To find books by author, year or title use search_books instead; for one book whose id
    you know use get_book.

    Returns {"data": [books], "served_by", "cache"}; each book has id, title, author, year, genre.
    """
    return await call_api("GET", "/books", params={"limit": limit})


@mcp.tool(annotations=READ_ONLY)
async def search_books(
    author: Annotated[
        str | None,
        Field(description="Part of the author's name, any case. Example: 'orwell' matches 'George Orwell'."),
    ] = None,
    year: Annotated[
        int | None,
        Field(description="Exact publication year, e.g. 1949. Not a range: for 'after 1940' search without it and filter the results."),
    ] = None,
    title: Annotated[
        str | None,
        Field(description="Part of the title, any case. Example: 'farm' matches 'Animal Farm'."),
    ] = None,
) -> dict[str, Any]:
    """Search the library's books by author, publication year and/or title.

    Use this when the user asks for books matching a criterion, e.g. "books by Orwell",
    "books published in 1949", "is there a book called Dune?". Filters can be combined;
    a book must match all filters that are given.

    Returns {"data": [books], "served_by", "cache"}; each book has id, title, author, year, genre.
    An empty list means no book matches. If you already know a book's id, use get_book instead.
    """
    return await call_api("GET", "/books/search", params={"author": author, "year": year, "title": title})


@mcp.tool(annotations=READ_ONLY)
async def get_book(book_id: BookId) -> dict[str, Any]:
    """Get one book by its id.

    Use this when you already have the id of a book (for example from an earlier search)
    and need its full details. To find books by author, year or title use search_books.

    Returns {"data": book, "served_by", "cache"}; the book has id, title, author, year, genre.
    """
    return await call_api("GET", f"/books/{book_id}")


@mcp.tool(annotations=CREATE)
async def create_book(title: Title, author: AuthorName, year: PublicationYear, genre: Genre = None) -> dict[str, Any]:
    """Add a new book to the library.

    Use this when the user asks to add or register a book, e.g. "add Dune by Frank Herbert, 1965".
    The library does not reject duplicates: if the book may already exist, check first with
    search_books (by title) and tell the user instead of adding it twice.
    This does not create an author entry; use create_author for that.

    Returns {"data": book} with the new book, including its new id.
    """
    return await call_api("POST", "/books", body={"title": title, "author": author, "year": year, "genre": genre})


@mcp.tool(annotations=UPDATE)
async def update_book(book_id: BookId, title: Title, author: AuthorName, year: PublicationYear, genre: Genre = None) -> dict[str, Any]:
    """Change an existing book. This REPLACES all its fields with the values given.

    Use this when the user asks to correct or change a book, e.g. "the year of 1984 is wrong, it is 1949".
    Because every field is replaced, first call get_book (or search_books) to read the current
    values, then pass them back unchanged together with the field(s) the user wants changed.
    Leaving genre empty removes the genre.

    Returns {"data": book} with the book as saved.
    """
    return await call_api(
        "PUT", f"/books/{book_id}", body={"title": title, "author": author, "year": year, "genre": genre}
    )


@mcp.tool(annotations=DELETE)
async def delete_book(book_id: BookId) -> dict[str, Any]:
    """Permanently delete a book from the library.

    Use this only when the user clearly asks to delete or remove a specific book. If you only
    know the title, find the id with search_books first, and confirm with the user if several
    books match. This cannot be undone.

    Returns {"data": null} on success; an error if no book has that id.
    """
    return await call_api("DELETE", f"/books/{book_id}")


# ================================================================ authors


@mcp.tool(annotations=READ_ONLY)
async def list_authors(
    name: Annotated[
        str | None,
        Field(description="Optional part of the author's name, any case, e.g. 'tolk' matches 'J. R. R. Tolkien'. Leave empty for all authors."),
    ] = None,
) -> dict[str, Any]:
    """List the library's authors, optionally only those whose name contains some text.

    Use this to see all authors, to find an author by name, or to get an author's id
    (needed by get_author, get_author_books, update_author and delete_author).

    Returns {"data": [authors], "served_by"}; each author has id, name, country, birthYear.
    """
    return await call_api("GET", "/authors", params={"name": name})


@mcp.tool(annotations=READ_ONLY)
async def get_author(author_id: AuthorId) -> dict[str, Any]:
    """Get one author's details (name, country, birth year) by the author's id.

    Use this when you already have the author's id. To find an author by name use list_authors.

    Returns {"data": author, "served_by", "cache"}; the author has id, name, country, birthYear.
    """
    return await call_api("GET", f"/authors/{author_id}")


@mcp.tool(annotations=READ_ONLY)
async def get_author_books(author_id: AuthorId) -> dict[str, Any]:
    """Get the books written by an author, given the author's id.

    Use this when you already have the author's id (from list_authors or get_author).
    If you only have the author's name, search_books(author=...) is simpler and gives the same books.
    Behind the scenes the Authors service asks the Books service for them.

    Returns {"data": [books], "served_by"}; each book has id, title, author, year, genre.
    """
    return await call_api("GET", f"/authors/{author_id}/books")


@mcp.tool(annotations=CREATE)
async def create_author(
    name: AuthorName,
    country: Annotated[str | None, Field(description="Country, e.g. 'UK'. Leave empty if unknown; do not guess.")] = None,
    birth_year: Annotated[int | None, Field(ge=1, description="Birth year, e.g. 1903. Must not be in the future. Leave empty if unknown.")] = None,
) -> dict[str, Any]:
    """Add a new author to the library's list of authors.

    Use this when the user asks to add or register an author. The library does not reject
    duplicates: check first with list_authors(name=...) whether the author already exists.
    Adding an author does not add any books; use create_book for those.

    Returns {"data": author} with the new author, including the new id.
    """
    return await call_api("POST", "/authors", body={"name": name, "country": country, "birthYear": birth_year})


@mcp.tool(annotations=UPDATE)
async def update_author(
    author_id: AuthorId,
    name: AuthorName,
    country: Annotated[str | None, Field(description="Country, e.g. 'UK'. Empty removes it.")] = None,
    birth_year: Annotated[int | None, Field(ge=1, description="Birth year, e.g. 1903. Empty removes it.")] = None,
) -> dict[str, Any]:
    """Change an existing author. This REPLACES all the author's fields with the values given.

    Use this when the user asks to correct an author's name, country or birth year.
    First call get_author (or list_authors) to read the current values, then pass them back
    unchanged together with the field(s) the user wants changed.
    It does not change the author name stored on that author's books.

    Returns {"data": author} with the author as saved.
    """
    return await call_api(
        "PUT", f"/authors/{author_id}", body={"name": name, "country": country, "birthYear": birth_year}
    )


@mcp.tool(annotations=DELETE)
async def delete_author(author_id: AuthorId) -> dict[str, Any]:
    """Permanently delete an author from the list of authors.

    Use this only when the user clearly asks to delete a specific author; find the id with
    list_authors first. The author's books are NOT deleted. This cannot be undone.

    Returns {"data": null} on success; an error if no author has that id.
    """
    return await call_api("DELETE", f"/authors/{author_id}")


if __name__ == "__main__":
    mcp.run()  # stdio transport
