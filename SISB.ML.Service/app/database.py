from __future__ import annotations

import os
from typing import Any

import pyodbc
from dotenv import load_dotenv

load_dotenv()

HISTORY_DAYS = int(os.getenv("SISB_ML_HISTORY_DAYS", "730"))

# The names and status values below match the SISB EF Core entities:
# SaleStatus.Confirmed, PartiallyReturned (stored as "Partially Returned"),
# Returned and Voided. Draft and Voided invoices are excluded.
#
# Return quantities are linked to the original SaleItem and deducted from
# the original sale date. All table names are intentionally unqualified,
# matching ApplicationDbContext's current table mapping/default schema.
DAILY_SALES_SQL = """
SELECT
    p.ProductId,
    p.Name AS ProductName,
    p.Unit,
    CONVERT(date, s.SaleDate) AS SaleDate,
    SUM(
        CASE
            WHEN si.Quantity - COALESCE(ret.ReturnedQuantity, 0) > 0
            THEN si.Quantity - COALESCE(ret.ReturnedQuantity, 0)
            ELSE 0
        END
    ) AS NetQuantity
FROM SaleItems AS si
INNER JOIN Sales AS s
    ON s.SaleId = si.SaleId
INNER JOIN Products AS p
    ON p.ProductId = si.ProductId
LEFT JOIN (
    SELECT
        SaleItemId,
        SUM(Quantity) AS ReturnedQuantity
    FROM SaleReturnItems
    GROUP BY SaleItemId
) AS ret
    ON ret.SaleItemId = si.SaleItemId
WHERE
    p.IsActive = 1
    AND s.Status IN ('Confirmed', 'Partially Returned', 'Returned')
    AND s.SaleDate >= DATEADD(day, ?, CONVERT(date, SYSUTCDATETIME()))
    AND s.SaleDate < DATEADD(day, 1, CONVERT(date, SYSUTCDATETIME()))
GROUP BY
    p.ProductId,
    p.Name,
    p.Unit,
    CONVERT(date, s.SaleDate)
ORDER BY
    p.ProductId,
    SaleDate;
"""


def _connect() -> pyodbc.Connection:
    connection_string = os.getenv("SISB_SQLSERVER_CONNECTION_STRING")
    if not connection_string:
        raise RuntimeError(
            "SISB_SQLSERVER_CONNECTION_STRING is not configured. "
            "Copy .env.example to .env and configure the SQL Server connection."
        )
    return pyodbc.connect(connection_string, timeout=15)


def _fetch_dicts(cursor: pyodbc.Cursor) -> list[dict[str, Any]]:
    columns = [column[0] for column in cursor.description or []]
    return [dict(zip(columns, row)) for row in cursor.fetchall()]


def fetch_daily_sales(product_id: int | None = None) -> list[dict[str, Any]]:
    """Read daily net demand from SISB for active products."""
    sql = DAILY_SALES_SQL
    parameters: list[Any] = [-HISTORY_DAYS]

    if product_id is not None:
        sql = sql.replace(
            "    AND s.SaleDate >= DATEADD",
            "    AND p.ProductId = ?\n    AND s.SaleDate >= DATEADD",
        )
        parameters.append(product_id)

    with _connect() as connection:
        cursor = connection.cursor()
        cursor.execute(sql, *parameters)
        return _fetch_dicts(cursor)


def fetch_active_product(product_id: int) -> dict[str, Any] | None:
    """Return the active product's identity and unit, if it exists."""
    with _connect() as connection:
        cursor = connection.cursor()
        cursor.execute(
            """
            SELECT ProductId, Name AS ProductName, Unit
            FROM Products
            WHERE ProductId = ? AND IsActive = 1;
            """,
            product_id,
        )
        rows = _fetch_dicts(cursor)
        return rows[0] if rows else None
