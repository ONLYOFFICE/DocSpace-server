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

namespace ASC.ActiveDirectory.Base.Expressions;
/// <summary>
/// Criteria
/// </summary>
public class Criteria : ICloneable
{
    private readonly List<Expression> _expressions = [];

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="expressions">Expressions</param>
    public Criteria(params Expression[] expressions)
    {
        _expressions.AddRange(expressions);
    }

    /// <summary>
    ///  Criteria as a string
    /// </summary>
    /// <returns>Criteria string</returns>
    public override string ToString()
    {
        var expressions = _expressions.Aggregate(string.Empty, (current, expr) => current + expr);
        return $"(|{expressions})";
    }

    /// <summary>
    /// Group of Expression union as Or
    /// </summary>
    /// <param name="expressions">Expressions</param>
    /// <returns>new Criteria</returns>
    public static Criteria Any(params Expression[] expressions)
    {
        return new Criteria(expressions);
    }

    #region ICloneable Members

    /// <summary>
    /// ICloneable implemetation
    /// </summary>
    /// <returns>Clone object</returns>
    public object Clone()
    {
        var cr = new Criteria();
        foreach (var ex in _expressions)
        {
            cr._expressions.Add(ex.Clone() as Expression);
        }
        return cr;
    }

    #endregion
}