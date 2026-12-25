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
  `BT/Wallet/WalletAccountCurrencyTests.cs::ApplyPromoCode_AccountCannotBeRead_ThrowsAndRedeemsNothing`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::ApplyPromoCode_AccountInEuro_TellsBillingTheCurrency`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::UpdateWalletPayment_AccountInEuro_BuysInEuro`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::CalculateWalletPayment_AccountInEuro_CalculatesInEuro`,
  `Unit/TariffServiceStrictReadTests.cs::GetAccountingAccountCurrencies_MarkedCurrencies_AreThoseOpenForAccounts`
- [x] 2.2 "Showing the prices of wallet services": `BT/Wallet/WalletAccountCurrencyTests.cs::GetWalletService_AccountInEuro_ShowsTheEuroPrice`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::GetPaymentQuotas_AccountInEuro_ShowsTheEuroPrice`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::GetQuotaPaymentInformation_PlanPaidFromAEuroWallet_ShowsTheTotalInEuro`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_OneReadIsNeverAnswered_ShowsWhatIsKnownAfterTheLimit`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_RepeatedDuringAFailure_AsksAndLogsOnce`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_ServiceIsDown_LogsOnceForAllPortals`,
  `Unit/WalletCurrencyHelperTests.cs::FindShownAccountCurrency_PortalsRefused_LogsEach`,
  `Unit/WalletCurrencyHelperTests.cs::FindShownAccountCurrency_FailureNotAboutThePortal_LogsOnceForAllPortals`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_BothServicesAreSilent_LogsEach`,
  `Unit/TariffServiceStrictReadTests.cs::ReadProductPriceInfo_BillingIsSilent_IsAFailureOfBilling`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::GetPaymentQuotas_PlanPaidFromTheWallet_ReadsTheBalanceOnce`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_AccountIsReadOnlyForAPriceInAnotherCurrency`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_SlowAccount_LeavesThePricesTheirOwnLimit`,
  `Unit/WalletCurrencyHelperTests.cs::GetShownPrices_PricesNeverAnswered_AreAskedAndLoggedOnce`,
  `Unit/TariffServiceStrictReadTests.cs::ReadProductPriceInfo_AccountingIsSilent_KeepsThePricesItAlreadyHas`,
  `Unit/TariffServiceStrictReadTests.cs::ReadProductPriceInfo_AnswerAfterTheLimit_IsKeptForTheNextRead`,
  `Unit/TariffServiceStrictReadTests.cs::ShownPrices_PriceReadFails_AsksOnceForTwoPages`; the minute and the limit of 5 s
  are CODE-ONLY (`WalletCurrencyHelper._shownFailureDuration`, `_shownReadTimeout`)
- [x] 2.3 "Upcoming payments": `BT/Wallet/WalletAccountCurrencyTests.cs::GetUpcomingPayments_AccountInEuro_ChargesTheEuroPrice`
- [x] 2.4 "Usage in several currencies": `Unit/WalletCurrencyRulesTests.cs`, `Unit/MonthlyUsageReportRowsTests.cs`
- [x] 2.5 "Prices are resolved per region and cached": `Unit/TenantQuotaPriceResolveTests.cs::WalletService_SkipsThePriceInRequestRegionCurrency`,
  `Unit/TenantQuotaPriceResolveTests.cs::PricesOfRegion_ArePlanPricesOnly`; the ten minutes of the quota list are CODE-ONLY
  (`CachedQuotaService._cacheExpiration`)
- [x] 2.6 "Wallet top-up": `BT/Wallet/WalletAccountCurrencyTests.cs::TopUpDeposit_AccountInEuro_AcceptsEuroOnly`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::TopUpDeposit_AccountCannotBeRead_ThrowsAndChargesNothing`,
  `Unit/WalletCurrencyRulesTests.cs::UnsupportedCurrencyMessage_NamesWhatIsAccepted`
- [x] 2.7 "Moving the subscription balance to the wallet": `BT/Checkout/SubscriptionMoveToWalletCurrencyTests.cs`, with an
  account in EUR, one the move opens or changes, and one that cannot be read before or after the move; an amount that rises
  during the move is `::MoveSubscriptionToWallet_RateRisesDuringTheMove_TopsUpTheDifference` there, one that cannot be read after it
  `::MoveSubscriptionToWallet_RateCannotBeReadAfterTheMove_BuysAtTheKnownAmount`; one that rises
  during the top-up is `::MoveSubscriptionToWallet_RateRisesDuringTheTopUp_TopsUpTheDifference` there and
  `Unit/TariffServiceWalletCoverageTests.cs::EnsureWalletBalance_AmountRoseAndTheBonusIsUnreadable_ChargesOnlyTheRise`,
  `::EnsureWalletBalance_TopUpForTheRiseIsUnconfirmed_LeavesItToThePayment`,
  `::EnsureWalletBalance_TopUpForTheRiseIsRefused_IsNotCovered`,
  `::EnsureWalletBalance_NothingToppedUp_DoesNotReadTheAmountAgain` and
  `::EnsureWalletBalance_AmountCannotBeReadAgain_KeepsTheKnownOne`; each refusal
  of the rate is `::MoveSubscriptionToWallet_NoRate_ThrowsAndMovesNothing` there and
  `Unit/TariffServiceStrictReadTests.cs::GetAccountingExchangeRate_RateNotGiven_ThrowsWithoutTheBody`; the price read now is
  `Unit/WalletCurrencyHelperTests.cs::GetWalletAmount_BasePriceHasChanged_CountsTheOneReadNow`, and a plan without a price is
  `Unit/WalletCurrencyHelperTests.cs::GetWalletAmount_ServiceNotPriced_ThrowsInsteadOfTheStoredPrice`,
  `Unit/TariffServiceStrictReadTests.cs::ReadWalletServicePrices_ServiceWithoutAPrice_IsNotAFreeOne` and
  `::ReadWalletServicePrices_NoPriceYet_IsAskedAgain`; that such a plan moves nothing is CODE-ONLY (the amount is read
  before the move, as in `::MoveSubscriptionToWallet_NoRate_ThrowsAndMovesNothing`), since the stand answers the prices for
  all portals at once. A failed or unreadable answer of billing is `::MoveSubscriptionToWallet_BillingAnswerIsNotTheMove_ThrowsAndBuysNothing`
- [x] 2.8 "Automatic renewal of a wallet subscription": `BT/Renewal/RenewalWithBonusTests.cs::Renewal_AccountCannotBeReadAtFirst_WaitsAndPaysInTheAccountCurrency`,
  and the thirty minutes, the stop, the unknown currency and the silence of the accounting service in
  `Unit/WalletRenewalRulesTests.cs` (`VerifyPeriod_IsThirtyMinutes`, `OutcomeOfUnreadPrice_*`, `AccountingSilence_*`); an add-on on an overdue tariff is
  `Unit/WalletRenewalRulesTests.cs::OutcomeOnOverdueTariff_EachCase`,
  `::IsDroppedOnOverdueTariff_OnlyWithoutAMainPlanAndAPaymentRequest`,
  `::IsMainPlanBeingRenewed_LooksForAMainPlanOfThePortalInBothLists`, `::AfterBillingAnswer_EachCase` and
  `BT/Renewal/WalletRenewalResumeTests.cs::Renewal_AddOnDueWhileTheMainPlanIsBeingRenewed_IsNotClosed`,
  `::ResumedRenewal_AddOnWhileTheMainPlanIsBeingRenewed_WaitsInTheJournal`,
  `::ResumedRenewal_AddOnOfAnOverdueTariff_IsClosedUnpaid`; that no letter goes out then is `OutcomeOnOverdueTariff_EachCase`, since
  the stand does not see letters; an amount that rises during the top-up is
  `BT/Renewal/RenewalWithBonusTests.cs::Renewal_RateRisesDuringTheTopUp_TopsUpTheDifference`; one log line
  per renewal and process for a price that cannot be read is CODE-ONLY
- [x] 2.9 "Automatic top-up settings": `BT/Wallet/WalletAccountCurrencyTests.cs::TenantWalletSettings_StoredInAnotherCurrencyThanTheAccount_AreShownInTheAccountCurrency`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::TenantWalletSettings_SavedWithoutACurrency_KeepNoCurrency`,
  `BT/Wallet/TopUpSettingsCurrencyTests.cs`, `Unit/WalletCurrencyRulesTests.cs::AutoTopUpRefusal_SaysWhatIsMissing`
- [x] 2.10 "Automatic top-up and low-balance watch": `BT/Wallet/WalletAccountCurrencyTests.cs::AutomaticTopUp_StoredInAnotherCurrencyThanTheAccount_ChargesTheAccountCurrency`,
  `BT/Wallet/WalletAccountCurrencyTests.cs::AutomaticTopUp_StoredWithoutACurrency_ChargesNothing`
- [x] 2.11 "Accounting price list of a wallet service": `Unit/WalletCurrencyHelperTests.cs::GetShownCurrencyCodes_AreByTheIdOfTheCurrency`
  and `BT/AccountingPrices/AccountingServicePricesTests.cs::GetAccountingServicePrices_KnownService_ReturnsItsPrices`; its
  502 and 500 are `::GetAccountingServicePrices_AccountingGivesNoPrices_Throws` there and
  `Unit/AccountingClientTests.cs::GetServicePrices_ServiceIsSilent_IsAFailureOfTheService`; the new fields in the answer are CODE-ONLY until the SDK has them
- [x] 2.12 `openspec validate --all --strict`; `api_test_coverage.py --spec billing`: 58
  operations, none uncalled; the change adds no operation

## 3. After the merge

- [ ] 3.1 Regenerate the OpenAPI documents and the SDKs (new fields, 500 and 502 responses)
- [ ] 3.2 Update the rows of `openspec/specs/billing/verification.md` when the change is archived. Behind the change now:
  "Request-region currency, else default region, else stored price" (a wallet service skips the region); the write of the
  top-up settings (the currency of the account, not any sub-account; the error names it); `moveSubscriptionToWallet` (the
  price of the accounting service, not of the quota; the reads before and after the move); "The accounting currencies
  list" (no longer a bare relay). The scenarios "Yearly plan in the catalogue" and "Yearly plan read as a service" (220
  without an accounting price) are held by `Unit/TenantQuotaPriceResolveTests.cs::NoPriceInfo_FallsBackToStoredPrice` only,
  since the stand now prices `adminyear`
