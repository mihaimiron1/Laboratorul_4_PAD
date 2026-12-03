# /// script
# requires-python = ">=3.12"
# dependencies = ["pandas>=2.2", "httpx>=0.27"]
# ///
"""Loads data/books.csv and data/authors.csv into the Library app, through its API.

Writes go through the API (POST /books, POST /authors), not straight into DynamoDB, so each
row is validated by the service and invalidates the cache like any real write.
Rows that already exist (same title + author, or same author name, any case) are skipped,
so the script can be run again safely.

  uv run data/seed.py --dry-run     # only show what would be added
  uv run data/seed.py               # add the missing rows to the API in AWS
  uv run data/seed.py --api-url http://localhost:8090     # docker compose instead
"""

import argparse
import os
import sys
from datetime import date
from pathlib import Path

import httpx
import pandas as pd

DATA_DIR = Path(__file__).parent
DEFAULT_API_URL = os.environ.get("LIBRARY_API_URL", "https://ibm9v1n911.execute-api.eu-north-1.amazonaws.com")
CURRENT_YEAR = date.today().year


# ---------------------------------------------------------------- 1. read and clean


def clean_text(series: pd.Series) -> pd.Series:
    """Trims spaces and turns empty strings into missing values."""
    return series.astype("string").str.strip().replace("", pd.NA)


def load_books() -> pd.DataFrame:
    df = pd.read_csv(DATA_DIR / "books.csv", dtype="string", encoding="utf-8")
    for column in ("title", "author", "genre"):
        df[column] = clean_text(df[column])
    df["year"] = pd.to_numeric(df["year"], errors="coerce").astype("Int64")

    problems = {
        "missing title, author or year": df[["title", "author", "year"]].isna().any(axis=1),
        "title longer than 200 characters": df["title"].str.len() > 200,
        f"year not between 1 and {CURRENT_YEAR}": ~df["year"].between(1, CURRENT_YEAR),
    }
    df = drop_invalid(df, problems, "books.csv")

    key = df["title"].str.lower() + "|" + df["author"].str.lower()
    duplicates = key.duplicated()
    report(df[duplicates], "books.csv", "duplicate title + author in the file")
    return df[~duplicates].reset_index(drop=True)


def load_authors() -> pd.DataFrame:
    df = pd.read_csv(DATA_DIR / "authors.csv", dtype="string", encoding="utf-8")
    for column in ("name", "country"):
        df[column] = clean_text(df[column])
    df["birth_year"] = pd.to_numeric(df["birth_year"], errors="coerce").astype("Int64")

    problems = {
        "missing name": df["name"].isna(),
        f"birth year after {CURRENT_YEAR}": df["birth_year"].notna() & (df["birth_year"] > CURRENT_YEAR),
    }
    df = drop_invalid(df, problems, "authors.csv")

    duplicates = df["name"].str.lower().duplicated()
    report(df[duplicates], "authors.csv", "duplicate name in the file")
    return df[~duplicates].reset_index(drop=True)


def drop_invalid(df: pd.DataFrame, problems: dict[str, pd.Series], file: str) -> pd.DataFrame:
    bad = pd.Series(False, index=df.index)
    for reason, mask in problems.items():
        mask = mask.fillna(True)  # a comparison with a missing value counts as invalid
        report(df[mask & ~bad], file, reason)
        bad |= mask
    return df[~bad]


def report(rows: pd.DataFrame, file: str, reason: str) -> None:
    for index, row in rows.iterrows():
        print(f"  skipped {file} line {index + 2}: {reason}  ->  {row.to_dict()}")


def value(x):
    """pandas missing values (NA) become JSON null; numpy ints become Python ints."""
    if pd.isna(x):
        return None
    return x.item() if hasattr(x, "item") else x


# ---------------------------------------------------------------- 2. compare with the API and load


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--api-url", default=DEFAULT_API_URL)
    parser.add_argument("--dry-run", action="store_true", help="only show what would be added")
    args = parser.parse_args()

    print("Reading the CSV files ...")
    books = load_books()
    authors = load_authors()
    print(f"  {len(books)} valid books, {len(authors)} valid authors")

    # Consistency between the two files (only a warning: the API does not link them).
    missing = sorted(set(books["author"]) - set(authors["name"]))
    if missing:
        print(f"  warning: authors of some books are not in authors.csv: {', '.join(missing)}")
    print("\nBooks per genre:")
    print(books["genre"].fillna("(none)").value_counts().to_string())

    with httpx.Client(base_url=args.api_url.rstrip("/"), timeout=30) as api:
        print(f"\nReading what is already in {args.api_url} ...")
        existing_books = pd.DataFrame(api.get("/books", params={"limit": 1000}).raise_for_status().json())
        existing_authors = pd.DataFrame(api.get("/authors").raise_for_status().json())
        print(f"  {len(existing_books)} books, {len(existing_authors)} authors")

        book_key = books["title"].str.lower() + "|" + books["author"].str.lower()
        existing_book_keys = set(
            (existing_books["title"].str.lower() + "|" + existing_books["author"].str.lower())
            if not existing_books.empty else []
        )
        new_books = books[~book_key.isin(existing_book_keys)]

        existing_names = set(existing_authors["name"].str.lower()) if not existing_authors.empty else set()
        new_authors = authors[~authors["name"].str.lower().isin(existing_names)]

        print(f"  to add: {len(new_authors)} authors, {len(new_books)} books")
        if args.dry_run:
            print("\n--dry-run: nothing was sent.")
            return 0

        failed = 0
        for _, row in new_authors.iterrows():
            body = {"name": row["name"], "country": value(row["country"]), "birthYear": value(row["birth_year"])}
            failed += not send(api, "/authors", body, row["name"])
        for _, row in new_books.iterrows():
            body = {"title": row["title"], "author": row["author"], "year": value(row["year"]), "genre": value(row["genre"])}
            failed += not send(api, "/books", body, f"{row['title']} ({row['author']})")

        print(f"\nDone: {len(new_authors) + len(new_books) - failed} added, {failed} failed.")
        return 1 if failed else 0


def send(api: httpx.Client, path: str, body: dict, label: str) -> bool:
    response = api.post(path, json=body)
    if response.is_success:
        print(f"  added {label}")
        return True
    print(f"  FAILED {label}: HTTP {response.status_code} {response.text}")
    return False


if __name__ == "__main__":
    sys.exit(main())
