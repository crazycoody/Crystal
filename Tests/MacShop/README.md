# Portable NPC shop tests

From the Crystal repository root with .NET 8, run

```sh
dotnet build Tests/MacShop -c Release -p:UsedAvaloniaProducts=
dotnet Tests/MacShop/bin/Release/net8.0/MacShop.dll
```

The test creates an empty temporary profile and sends sample NPC shop packets through the original GameScene. It draws the shop at 800×600 and 1024×768, clicks the original goods rows, exercises the scrollbar and checks item variants, currency, rate rounding, stack limits and bag capacity. It cancels the amount dialogs before checkout. A successful run prints `PASS MacShop`.

For a live purchase, select a visible row of `NPCGoodsDialog.Cells`, then click `BuyButton`. If the item has multiple listings, repeat inside `NPCSubGoodsDialog`. Stackable purchases open `MirAmountBox`. The server validates the submitted listing ID, price and quantity.
