// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY; without even the implied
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

const { test } = require("node:test");
const assert = require("node:assert/strict");

const { mayJoinInSpaces } = require("./roomNames.js");

const admin = { tenantId: 1, isAdmin: true };
const member = { tenantId: 1, isAdmin: false };

test("an administrator joins the installation backup room and the backup room of their own portal", () => {
  assert.equal(mayJoinInSpaces("backup", admin), true);
  assert.equal(mayJoinInSpaces("1-backup", admin), true);
});

test("an administrator does not join the backup room of another portal", () => {
  assert.equal(mayJoinInSpaces("12-backup", admin), false);
  assert.equal(mayJoinInSpaces("2-backup", admin), false);
});

test("a member joins no backup room", () => {
  assert.equal(mayJoinInSpaces("backup", member), false);
  assert.equal(mayJoinInSpaces("1-backup", member), false);
});

test("nobody joins the members' plugins room by its full name", () => {
  assert.equal(mayJoinInSpaces("members-webplugins", admin), false);
  assert.equal(mayJoinInSpaces("1-members-webplugins", admin), false);
});

test("other rooms keep their rules", () => {
  assert.equal(mayJoinInSpaces("restore", member), true);
  assert.equal(mayJoinInSpaces("storage-encryption", member), true);
  assert.equal(mayJoinInSpaces(["backup"], admin), false);
});
