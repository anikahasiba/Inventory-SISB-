from datetime import date, timedelta

from app.features import build_panels, make_feature_row


def test_daily_panel_fills_no_sale_days_with_zero():
    rows = [
        {
            "ProductId": 10,
            "ProductName": "Rice",
            "Unit": "kg",
            "SaleDate": date(2026, 1, 1),
            "NetQuantity": 4,
        },
        {
            "ProductId": 10,
            "ProductName": "Rice",
            "Unit": "kg",
            "SaleDate": date(2026, 1, 3),
            "NetQuantity": 2,
        },
    ]

    panel = build_panels(rows, as_of_date=date(2026, 1, 3))[10]

    assert panel.dates == [
        date(2026, 1, 1),
        date(2026, 1, 2),
        date(2026, 1, 3),
    ]
    assert panel.quantities == [4.0, 0.0, 2.0]


def test_feature_row_only_uses_previous_observations():
    history = [float(value) for value in range(1, 29)]
    target_date = date(2026, 3, 1)

    row = make_feature_row(10, target_date, history)

    assert row["lag_1"] == 28.0
    assert row["lag_7"] == 22.0
    assert row["lag_14"] == 15.0
    assert row["lag_28"] == 1.0
    assert row["rolling_sum_7"] == sum(range(22, 29))
    assert row["time_index"] == 28
