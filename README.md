# Shared Coupon Expiry Plan

Assign synthetic vouchers to scheduled activities before expiration while preserving more flexible vouchers.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

Add `--summary` after the input path for a readable terminal report.

## Input and allocation rules

List `activities` with unique `id` values, `date`, and `category`. List `vouchers` with unique `id` values, `starts`, `expires`, and allowed `categories`. Dates are `YYYY-MM-DD`. A voucher applies on both its start and expiration date. An empty category list accepts all categories. Use at most 200 activities and 200 vouchers.

Each activity gets up to one voucher and each voucher is single-use. The plan maximizes the number of matched activities. It considers vouchers that fit fewer activities first, breaking ties by earlier expiration and then by voucher ID. It keeps earlier assignments when the next voucher can cover an unassigned activity. If every eligible activity already has an assignment, it can reassign prior matches to make room. The report lists unused vouchers separately.

Each activity reports the number of eligible vouchers and an allocation status. `ineligible` means none could cover that activity. `allocated-elsewhere` means eligible vouchers were assigned to other activities. `matched` identifies an activity with a voucher.

The example uses synthetic activities and offers.


## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.
