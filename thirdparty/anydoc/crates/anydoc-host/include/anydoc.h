/* Copyright (C) Ascensio System SIA, 2009-2026
 *
 * This program is a free software product. You can redistribute it and/or
 * modify it under the terms of the GNU Affero General Public License (AGPL)
 * version 3 as published by the Free Software Foundation, together with the
 * additional terms provided in the LICENSE file.
 *
 * This program is distributed WITHOUT ANY WARRANTY, without even the implied
 * warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
 * details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
 *
 * You can contact Ascensio System SIA by email at info@onlyoffice.com
 * or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
 * LV-1050, Latvia, European Union.
 *
 * The interactive user interfaces in modified versions of the Program
 * are required to display Appropriate Legal Notices in accordance with
 * Section 5 of the GNU AGPL version 3.
 *
 * No trademark rights are granted under this License.
 *
 * All non-code elements of the Product, including illustrations,
 * icon sets, and technical writing content, are licensed under the
 * Creative Commons Attribution-ShareAlike 4.0 International License:
 * https://creativecommons.org/licenses/by-sa/4.0/legalcode
 *
 * This license applies only to such non-code elements and does not
 * modify or replace the licensing terms applicable to the Program's
 * source code, which remains licensed under the GNU Affero General
 * Public License v3.
 *
 * SPDX-License-Identifier: AGPL-3.0-only
 */

/*
 * anydoc: converts a document to Markdown inside a WebAssembly sandbox.
 *
 * Every function returns an anydoc_status (the codes of the anydoc-abi crate)
 * except anydoc_abi_version. No function panics or unwinds across this
 * boundary; a host panic is ANYDOC_INTERNAL.
 *
 * A session converts one document: create, input, write the document into the
 * returned buffer, convert, read the output or the error, free. A handle is
 * never reused: a call with a null or freed handle returns
 * ANYDOC_INVALID_ARGUMENT, and so does a call out of this order.
 *
 * Pointer lifetimes:
 * - the message of anydoc_init lives as long as the process;
 * - the input buffer of anydoc_session_input is valid for writes of exactly
 *   len bytes until anydoc_session_convert or anydoc_session_free;
 * - the output of anydoc_session_output and the message of
 *   anydoc_session_error stay valid and unchanged until anydoc_session_free.
 *
 * Threads: a session is used by one thread at a time, except
 * anydoc_session_cancel, which may be called from any thread while
 * anydoc_session_convert runs. Different sessions run in parallel.
 */

#ifndef ANYDOC_H
#define ANYDOC_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef int32_t anydoc_status;

#define ANYDOC_OK 0
#define ANYDOC_UNSUPPORTED 1
#define ANYDOC_NEEDS_OCR 2
#define ANYDOC_MALFORMED 3
#define ANYDOC_ENCRYPTED 4
#define ANYDOC_RESOURCE_LIMIT 5
#define ANYDOC_MISSING_PART 6
#define ANYDOC_IO 7
#define ANYDOC_MEMORY_LIMIT 100
#define ANYDOC_TIMEOUT 101
#define ANYDOC_CANCELLED 102
#define ANYDOC_INTERNAL 103
#define ANYDOC_INVALID_ARGUMENT 104
#define ANYDOC_MODULE_LOAD 105

typedef uintptr_t anydoc_session;

/* The ABI version this library implements. */
uint32_t anydoc_abi_version(void);

/*
 * Loads the embedded module once per process. ANYDOC_MODULE_LOAD when this
 * CPU or build cannot run it, with the runtime's message in message and
 * message_len; an empty message otherwise.
 */
anydoc_status anydoc_init(const uint8_t **message, size_t *message_len);

/*
 * Creates a session whose guest memory is capped at max_memory_bytes and whose
 * every guest call ends after timeout_millis. Both are positive. Loads the
 * module first when anydoc_init has not run, and fails with its status when
 * it cannot.
 */
anydoc_status anydoc_session_create(uint64_t max_memory_bytes, uint64_t timeout_millis,
                                    anydoc_session *session);

/*
 * Allocates the input buffer of len bytes in guest memory and stores the file
 * extension (at most 64 bytes, with or without the dot) after it. The caller
 * writes the document into *input. ANYDOC_MEMORY_LIMIT when the buffer does
 * not fit the session's memory limit.
 */
anydoc_status anydoc_session_input(anydoc_session session, uint64_t len,
                                   const uint8_t *extension, size_t extension_len,
                                   uint8_t **input);

/*
 * Converts the input. ANYDOC_OK, a status of the document (unsupported,
 * malformed, encrypted, ...), ANYDOC_MEMORY_LIMIT, ANYDOC_TIMEOUT,
 * ANYDOC_CANCELLED or ANYDOC_INTERNAL for a trap of the guest.
 */
anydoc_status anydoc_session_convert(anydoc_session session);

/* The UTF-8 Markdown of a successful conversion. */
anydoc_status anydoc_session_output(anydoc_session session, const uint8_t **output,
                                    size_t *output_len);

/* The UTF-8 message of the failed step; empty when nothing failed. */
anydoc_status anydoc_session_error(anydoc_session session, const uint8_t **message,
                                   size_t *message_len);

/*
 * Cancels the session from any thread: a running conversion ends
 * ANYDOC_CANCELLED, a later one does not start.
 */
anydoc_status anydoc_session_cancel(anydoc_session session);

/* Releases the session and every pointer it returned. */
anydoc_status anydoc_session_free(anydoc_session session);

#ifdef __cplusplus
}
#endif

#endif
