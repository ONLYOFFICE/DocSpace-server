# Tasks

Branch `feature/multi-currency-v4.1`.

## 1. Server

- [x] 1.1 Strict reads of the balance, the price and the rate; the pure decisions in `WalletCurrencyRules`
- [x] 1.2 `topUpDeposit`, `moveSubscriptionToWallet`, `getCheckoutSetupUrl`, `applyPromoCode`, the wallet settings
- [x] 1.3 Prices in the lists, of the current quota and of the upcoming payments
- [x] 1.4 The renewal waits when its currency or amount cannot be read
- [x] 1.5 The merged usage totals and the monthly report
- [x] 1.6 Descriptions and response codes of the changed operations

## 2. Checks

`Unit` is `common/Tests/ASC.Core.Common.Tests`, `BT` is `web/ASC.Web.Api.Billing.Tests/Tests`.

- [x] 2.1 "Currency of the wallet": `Unit/WalletCurrencyHelperTests.cs::GetWalletCurrency_NoAccount_IsTheRegionsWhenOpenElseTheDefault`,
  `Unit/WalletCurrencyHelperTests.cs::GetWalletCurrency_BalanceOrCurrenciesCannotBeRead_Throws`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::GetCheckoutSetupUrl_AccountInEuro_TellsBillingTheCurrency`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::ApplyPromoCode_AccountCannotBeRead_ThrowsAndRedeemsNothing`
- [x] 2.2 "Showing the prices of wallet services": `BT/Wallet/WalletAccountCurrencyTests.cs::GetWalletService_AccountInEuro_ShowsTheEuroPrice`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::GetPaymentQuotas_AccountInEuro_ShowsTheEuroPrice`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::GetQuotaPaymentInformation_PlanPaidFromAEuroWallet_ShowsTheTotalInEuro`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_OneReadIsNeverAnswered_ShowsWhatIsKnownAfterTheLimit`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_RepeatedDuringAFailure_AsksAndLogsOnce`; the minute is CODE-ONLY
  (`WalletCurrencyHelper._shownFailureDuration`)
- [x] 2.3 "Upcoming payments": `BT/Wallet/WalletAccountCurrencyTests.cs::GetUpcomingPayments_AccountInEuro_ChargesTheEuroPrice`
- [x] 2.4 "Usage in several currencies": `Unit/WalletCurrencyRulesTests.cs`, `Unit/MonthlyUsageReportRowsTests.cs`
- [x] 2.5 "Prices are resolved per region and cached": `Unit/TenantQuotaPriceResolveTests.cs::WalletService_SkipsThePriceInRequestRegionCurrency`,
  `Unit/TenantQuotaPriceResolveTests.cs::PricesOfRegion_ArePlanPricesOnly`
- [x] 2.6 "Wallet top-up": `BT/Wallet/WalletAccountCurrencyTests.cs::TopUpDeposit_AccountInEuro_AcceptsEuroOnly`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::TopUpDeposit_AccountCannotBeRead_ThrowsAndChargesNothing`
- [x] 2.7 "Moving the subscription balance to the wallet": `BT/Checkout/SubscriptionMoveToWalletCurrencyTests.cs`, with an
  account in EUR, one the move opens, and one that cannot be read before or after the move; the 402 without a rate
  is `Unit/WalletCurrencyHelperTests.cs::GetWalletAmount_NoRateBetweenTheCurrencies_IsABillingRefusal`, its status is CODE-ONLY
- [x] 2.8 "Automatic renewal of a wallet subscription": `BT/Renewal/RenewalWithBonusTests.cs::Renewal_AccountCannotBeReadAtFirst_WaitsAndPaysInTheAccountCurrency`,
  and the thirty minutes, the stop and the missing rate in `Unit/WalletRenewalRulesTests.cs` (`OutcomeOfUnreadPrice_*`)
- [x] 2.9 "Automatic top-up settings": `BT/Wallet/WalletAccountCurrencyTests.cs::TenantWalletSettings_StoredInAnotherCurrencyThanTheAccount_AreShownInTheAccountCurrency`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::TenantWalletSettings_SavedWithoutACurrency_KeepNoCurrency`,
  `BT/Wallet/TopUpSettingsCurrencyTests.cs`
- [x] 2.10 "Automatic top-up and low-balance watch": `BT/Wallet/WalletAccountCurrencyTests.cs::AutomaticTopUp_StoredInAnotherCurrencyThanTheAccount_ChargesTheAccountCurrency`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::AutomaticTopUp_StoredWithoutACurrency_ChargesNothing`
- [x] 2.11 "Accounting price list of a wallet service": `Unit/WalletCurrencyHelperTests.cs::GetShownCurrencyCodes_AreByTheIdOfTheCurrency`
  and `BT/AccountingPrices/AccountingServicePricesTests.cs::GetAccountingServicePrices_KnownService_ReturnsItsPrices`; the
  new fields in the answer are CODE-ONLY until the SDK has them
- [x] 2.12 `openspec validate --all --strict`; `api_test_coverage.py --spec billing`: 58
  operations, none uncalled; the change adds no operation

## 3. After the merge

- [ ] 3.1 Regenerate the OpenAPI documents and the SDKs (new fields, 502 responses)
- [ ] 3.2 Update the rows of `openspec/specs/billing/verification.md` when the change is archived
