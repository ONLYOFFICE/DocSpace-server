// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Web.Api.Billing.Tests.Tests.Bonus;

/// <summary>
/// Redeeming a promo code (<c>POST payment/promoCode</c>): the code goes to billing, which credits its bonus at once or
/// later, and a code billing refuses comes back with billing's reason code for the client to show its own text. Until bug
/// 85527 was fixed, a code was redeemed for a portal whose customer had no payment method set; such a request is now
/// refused before the code reaches billing.
/// </summary>
public class PromoCodeTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string ApplyPromoCodeRoute = "/billing/applypromocode";

    [Fact]
    public async Task ApplyPromoCode_BillingCreditsTheBonus_ReturnsItAndSendsTheCodeWithTheInitiator()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":10.0000,"Currency":"USD","ExpiresAt":"2027-02-07T12:00:00Z"}""");

        // Act
        var bonus = (await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken)).Response;

        // Assert
        bonus.Status.Should().Be(PromoCodeStatus.Completed);
        bonus.Amount.Should().Be(10);
        bonus.Currency.Should().Be("USD");
        bonus.ExpiresAt!.UtcTime.Should().Be(new DateTime(2027, 2, 7, 12, 0, 0, DateTimeKind.Utc));

        var call = PaymentCalls.Should().ContainSingle(c => c.Route == ApplyPromoCodeRoute).Subject;
        BillingValue(call, "Code").Should().Be(PromoCode);
        BillingValue(call, "Initiator").Should().Be(Owner.Id.ToString());
        // The portal domain names the billing customer if the bonus creates it.
        BillingValue(call, "SiteName").Should().Be(PortalDomain);
    }

    // The initiator is the id of the user who redeems the code, as a top-up sends its participant; until bug 85549 it was
    // the e-mail, and the bonus rows of the operations report had no Contact. The payer here is a member, so the owner's
    // id cannot pass for it.
    [Fact]
    [Trait("Bug", "85549")]
    public async Task ApplyPromoCode_MemberWhoIsThePayer_SendsTheCallersIdAsTheInitiator()
    {
        // Arrange
        var payer = await InviteMember(EmployeeType.User);
        Payments.Customer(payer.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":10,"Currency":"USD","ExpiresAt":null}""");
        await _webApiClient.Authenticate(payer);

        // Act
        await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken);

        // Assert
        var call = PaymentCalls.Should().ContainSingle(c => c.Route == ApplyPromoCodeRoute).Subject;
        BillingValue(call, "Initiator").Should().Be(payer.Id.ToString());
    }

    // The billing service may send the expiry without an offset, or with an offset of its own; the answer gives it the
    // portal's offset and keeps the moment. The test portal is in UTC, so an offset taken for the host's zone shows
    // wherever the host is not in UTC.
    [Theory]
    [InlineData("2027-02-07T12:00:00")]
    [InlineData("2027-02-07T17:00:00+05:00")]
    public async Task ApplyPromoCode_ExpiryWithoutAnOffsetOrWithAnother_KeepsItsMomentWithAnOffset(string expiresAt)
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            $$"""{"Status":"completed","Amount":10,"Currency":"USD","ExpiresAt":"{{expiresAt}}"}""");

        // Act
        var bonus = await RawResponseAsync(HttpMethod.Post, "api/2.0/portal/payment/promoCode", $$"""{"promoCode":"{{PromoCode}}"}""");

        // Assert
        ShouldCarryAnOffset(bonus.GetProperty("expiresAt"), new DateTime(2027, 2, 7, 12, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task ApplyPromoCode_CurrencyInLowerCase_IsPassedOnInUpperCase()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":10,"Currency":"usd","ExpiresAt":null}""");

        // Act
        var bonus = (await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken)).Response;

        // Assert
        bonus.Currency.Should().Be("USD");
    }

    [Fact]
    public async Task ApplyPromoCode_CodeWithSurroundingSpaces_SendsItTrimmed()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":10,"Currency":"USD","ExpiresAt":null}""");

        // Act
        await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto($"  {PromoCode}  "), TestContext.Current.CancellationToken);

        // Assert
        var call = PaymentCalls.Should().ContainSingle(c => c.Route == ApplyPromoCodeRoute).Subject;
        BillingValue(call, "Code").Should().Be(PromoCode);
    }

    [Fact]
    public async Task ApplyPromoCode_BillingCreditsTheBonusLater_ReturnsPendingWithoutExpiry()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"pending","Amount":5,"Currency":"USD","ExpiresAt":null}""");

        // Act
        var bonus = (await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken)).Response;

        // Assert
        bonus.Status.Should().Be(PromoCodeStatus.Pending);
        bonus.Amount.Should().Be(5);
        bonus.ExpiresAt.Should().BeNull();
    }

    [Theory]
    [InlineData("""{"Message":"error: promo_not_found"}""", "promo_not_found")]
    [InlineData("""{"Message":"error: promo_already_used","Code":"promo_already_used"}""", "promo_already_used")]
    public async Task ApplyPromoCode_BillingRefusesTheCode_ThrowsBadRequestWithTheReasonCode(string answer, string reason)
    {
        // Arrange
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute, answer);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain(reason);
        PaymentCalls.Count(c => c.Route == ApplyPromoCodeRoute).Should().Be(1, "a refused code is reported, not tried again");
    }

    [Fact]
    public async Task ApplyPromoCode_BillingDoesNotKnowThePortal_ThrowsPaymentRequired()
    {
        // Arrange: the customer has a card, but no answer is set for the code, so billing answers "cannot find" as it
        // does for an unknown portal.
        Payments.Customer(Owner.Email);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(402);
        exception.ErrorContent!.ToString().Should().Contain("cannot find");
        PaymentCalls.Count(c => c.Route == ApplyPromoCodeRoute).Should().Be(1);
    }

    [Fact]
    public async Task ApplyPromoCode_BillingFailsOnItsSide_ThrowsPaymentRequiredNotARefusal()
    {
        // Arrange: promo_failed comes in the shape of a refusal, but the code may have been redeemed all the same.
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Message":"error: promo_failed","Code":"promo_failed"}""");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(402);
        exception.ErrorContent!.ToString().Should().Contain("promo_failed");
        PaymentCalls.Count(c => c.Route == ApplyPromoCodeRoute).Should().Be(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ApplyPromoCode_EmptyCode_ThrowsBadRequestWithoutAskingBilling(string code)
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(code), TestContext.Current.CancellationToken));

        // Assert: refused by the validation of the trimmed code, not by billing.
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("The PromoCode field is required.");
        PaymentCalls.Should().NotContain(c => c.Route == ApplyPromoCodeRoute);
    }

    [Fact]
    public async Task ApplyPromoCode_CodeOfHundredCharacters_IsPassedToBilling()
    {
        // Arrange
        var code = new string('A', 100);
        Payments.Customer(Owner.Email);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":10,"Currency":"USD","ExpiresAt":null}""");

        // Act
        await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(code), TestContext.Current.CancellationToken);

        // Assert
        var call = PaymentCalls.Should().ContainSingle(c => c.Route == ApplyPromoCodeRoute).Subject;
        BillingValue(call, "Code").Should().Be(code);
    }

    [Fact]
    public async Task ApplyPromoCode_CodeLongerThanHundredCharacters_ThrowsBadRequestWithoutAskingBilling()
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(new string('A', 101)), TestContext.Current.CancellationToken));

        // Assert: refused by the length check, not by billing.
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("The field PromoCode must be a string with a maximum length of 100.");
        PaymentCalls.Should().NotContain(c => c.Route == ApplyPromoCodeRoute);
    }

    // The web client offers the promo code field only once a payment method is set; the API refuses the same way. The
    // code itself would be accepted, so only the check of the payment method can stop it.
    [Theory]
    [Trait("Bug", "85527")]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ApplyPromoCode_PaymentMethodNotSet_ThrowsPaymentRequiredWithoutAskingBilling(int paymentMethodStatus)
    {
        // Arrange
        Payments.Customer(Owner.Email, paymentMethodStatus);
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":1,"Currency":"USD","ExpiresAt":null}""");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(402);
        exception.ErrorContent!.ToString().Should().Contain("payment_method_required");
        PaymentCalls.Should().NotContain(c => c.Route == ApplyPromoCodeRoute);
    }

    [Fact]
    [Trait("Bug", "85527")]
    public async Task ApplyPromoCode_PortalIsNotABillingCustomer_ThrowsNotFoundWithoutAskingBilling()
    {
        // Arrange: no customer is set, so billing answers "cannot find" for the customer of the portal.
        Payments.On(PaymentService.Billing, "POST", ApplyPromoCodeRoute,
            """{"Status":"completed","Amount":1,"Currency":"USD","ExpiresAt":null}""");

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(404);
        exception.ErrorContent!.ToString().Should().Contain("Customer could not be found");
        PaymentCalls.Should().NotContain(c => c.Route == ApplyPromoCodeRoute);
    }

    [Fact]
    public async Task ApplyPromoCode_RequestWithoutABody_ThrowsBadRequestWithoutAskingBilling()
    {
        // Arrange
        Payments.Customer(Owner.Email);

        // Act: a JSON request with an empty body, as the TS client sends it. The generated C# client sends no
        // Content-Type without a body, which ASP.NET answers with 415 before DocSpace sees the request.
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/2.0/portal/payment/promoCode")
        {
            Content = new StringContent(string.Empty, Encoding.UTF8, "application/json")
        };
        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        PaymentCalls.Should().NotContain(c => c.Route == ApplyPromoCodeRoute);
    }

    [Fact]
    public async Task ApplyPromoCode_Anonymous_ThrowsUnauthorizedWithoutAskingBilling()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        await _webApiClient.Authenticate(null);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.ApplyPromoCodeAsync(new ApplyPromoCodeRequestDto(PromoCode), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        PaymentCalls.Should().NotContain(c => c.Route == ApplyPromoCodeRoute);
    }
}
