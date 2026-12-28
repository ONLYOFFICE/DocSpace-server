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

namespace ASC.EventBus.RabbitMQ.Log;
internal static partial class EventBusRabbitMQLogger
{
    [LoggerMessage(LogLevel.Warning, "Could not publish event: {eventId} after {timeout}s")]
    public static partial void WarningCouldNotPublishEvent(this ILogger<EventBusRabbitMQ> logger, Guid eventId, double timeout, Exception exception);

    [LoggerMessage(LogLevel.Trace, "Publishing event to RabbitMQ: {eventId}")]
    public static partial void TracePublishingEvent(this ILogger<EventBusRabbitMQ> logger, Guid eventId);

    [LoggerMessage(LogLevel.Information, "Subscribing to event {eventName} with {eventHandler}")]
    public static partial void InformationSubscribing(this ILogger<EventBusRabbitMQ> logger, string eventName, string eventHandler);

    [LoggerMessage(LogLevel.Information, "Unsubscribing from event {eventName}")]
    public static partial void InformationUnsubscribing(this ILogger<EventBusRabbitMQ> logger, string eventName);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: could not unbind event {eventName} from the queue")]
    public static partial void WarningCouldNotUnbindEvent(this ILogger<EventBusRabbitMQ> logger, string eventName, Exception exception);

    [LoggerMessage(LogLevel.Trace, "Starting RabbitMQ basic consume")]
    public static partial void TraceStartingBasicConsume(this ILogger<EventBusRabbitMQ> logger);

    [LoggerMessage(LogLevel.Trace, "Consumer tag {consumerTag} already exist. Cancelled BasicConsume again")]
    public static partial void TraceConsumerTagExist(this ILogger<EventBusRabbitMQ> logger, string consumerTag);

    [LoggerMessage(LogLevel.Error, "StartBasicConsume can't call on _consumerChannel == null")]
    public static partial void ErrorStartBasicConsumeCantCall(this ILogger<EventBusRabbitMQ> logger);

    [LoggerMessage(LogLevel.Error, "----- ERROR Processing message \"{message}\"")]
    public static partial void ErrorProcessingMessage(this ILogger<EventBusRabbitMQ> logger, string message, Exception exception);

    [LoggerMessage(LogLevel.Trace, "Creating RabbitMQ consumer channel")]
    public static partial void TraceCreatingConsumerChannel(this ILogger<EventBusRabbitMQ> logger);

    [LoggerMessage(LogLevel.Information, "Channel was recreated successfully")]
    public static partial void InfoCreatedConsumerChannel(this ILogger<EventBusRabbitMQ> logger);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: Consumer channel callback exception")]
    public static partial void WarningCallbackException(this ILogger<EventBusRabbitMQ> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: Recreating consumer channel ")]
    public static partial void WarningRecreatingChannel(this ILogger<EventBusRabbitMQ> logger);

    [LoggerMessage(LogLevel.Trace, "Processing RabbitMQ event: {eventName}")]
    public static partial void TraceProcessingEvent(this ILogger<EventBusRabbitMQ> logger, string eventName);

    [LoggerMessage(LogLevel.Warning, "No subscription for RabbitMQ event: {eventName}")]
    public static partial void WarningNoSubscription(this ILogger<EventBusRabbitMQ> logger, string eventName);

    [LoggerMessage(LogLevel.Debug, "RabbitMQ: Before reject event: {eventName}.  Message {message}")]
    public static partial void DebugBeforeRejectEvent(this ILogger<EventBusRabbitMQ> logger, string eventName, string message);

    [LoggerMessage(LogLevel.Debug, "RabbitMQ: Before nack event: {eventName}. Message {message}")]
    public static partial void DebugBeforeNackEvent(this ILogger<EventBusRabbitMQ> logger, string eventName, string message);

    [LoggerMessage(LogLevel.Debug, "RabbitMQ: reject event: {eventName}")]
    public static partial void DebugRejectEvent(this ILogger<EventBusRabbitMQ> logger, string eventName);

    [LoggerMessage(LogLevel.Debug, "RabbitMQ: nack event: {eventName}")]
    public static partial void DebugNackEvent(this ILogger<EventBusRabbitMQ> logger, string eventName);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: unknown event: {eventName}. Subscription not found")]
    public static partial void WarningUnknownEvent(this ILogger<EventBusRabbitMQ> logger, string eventName);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: model is shutdown: {cause}")]
    public static partial void WarningModelIsShutdown(this ILogger<EventBusRabbitMQ> logger, string cause, Exception exception);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: could not initialize the event bus, next attempt in {delay}s")]
    public static partial void WarningCouldNotInitialize(this ILogger<EventBusRabbitMQ> logger, double delay, Exception exception);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: could not recreate consumer channel, next attempt in {delay}s")]
    public static partial void WarningCouldNotRecreateChannel(this ILogger<EventBusRabbitMQ> logger, double delay, Exception exception);

    [LoggerMessage(LogLevel.Debug, "RabbitMQ: skipped event {eventName} with delivery tag {deliveryTag}: its channel is closed, the broker will redeliver it")]
    public static partial void DebugSkipDeliveryOnClosedChannel(this ILogger<EventBusRabbitMQ> logger, string eventName, ulong deliveryTag);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: could not settle delivery tag {deliveryTag}: its channel is closed, the broker will redeliver it")]
    public static partial void WarningSettleOnClosedChannel(this ILogger<EventBusRabbitMQ> logger, ulong deliveryTag, Exception exception);

    [LoggerMessage(LogLevel.Error, "RabbitMQ: could not deserialize event {eventName}, rejected")]
    public static partial void ErrorDeserializingEvent(this ILogger<EventBusRabbitMQ> logger, string eventName, Exception exception);

    [LoggerMessage(LogLevel.Warning, "RabbitMQ: consumer {consumerTag} was cancelled by the broker, its queue is declared and bound again")]
    public static partial void WarningConsumerCancelledByBroker(this ILogger<EventBusRabbitMQ> logger, string consumerTag);
}