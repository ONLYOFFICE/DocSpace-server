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

namespace ASC.Data.Storage;

///<summary>
/// Interface for working with files
///</summary>
public interface IDataStore
{
    IDataWriteOperator CreateDataWriteOperator(
            CommonChunkedUploadSession chunkedUploadSession,
            CommonChunkedUploadSessionHolder sessionHolder,
            bool isConsumerStorage = false);
    string GetBackupExtension(bool isConsumerStorage = false);

    IQuotaController QuotaController { get; set; }
    IDataStoreValidator DataStoreValidator { get; set; }

    TimeSpan GetExpire(string domain);

    ///<summary>
    /// Get absolute Uri for html links to handler
    ///</summary>
    ///<param name="path"></param>
    ///<returns></returns>
    Task<Uri> GetUriAsync(string path);

    ///<summary>
    /// Get absolute Uri for html links to handler
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    ///<returns></returns>
    Task<Uri> GetUriAsync(string domain, string path);

    /// <summary>
    /// Get absolute Uri for html links to handler
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="expire"></param>
    /// <param name="headers"></param>
    /// <returns></returns>
    Task<Uri> GetPreSignedUriAsync(string domain, string path, TimeSpan expire, IEnumerable<string> headers);

    ///<summary>
    /// Supporting generate uri to the file
    ///</summary>
    ///<returns></returns>
    bool IsSupportInternalUri { get; }

    ///<summary>
    /// Supporting generate uri to the file
    ///</summary>
    ///<returns></returns>
    bool IsSupportCdnUri { get; }


    /// <summary>
    /// Get absolute Uri for html links
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="expire"></param>
    /// <param name="headers"></param>
    /// <returns></returns>
    Task<Uri> GetInternalUriAsync(string domain, string path, TimeSpan expire, IEnumerable<string> headers);

    /// <summary>
    /// Get absolute Uri via CDN for html links
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="expire"></param>
    /// <param name="headers"></param>
    /// <returns></returns>
    Task<Uri> GetCdnPreSignedUriAsync(string domain, string path, TimeSpan expire, IEnumerable<string> headers);

    ///<summary>
    /// A stream of read-only. In the case of the C3 stream NetworkStream general, and with him we have to work
    /// Very carefully as a Jedi cutter groin lightsaber.
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    ///<returns></returns>
    Task<Stream> GetReadStreamAsync(string domain, string path);

    ///<summary>
    /// A stream of read-only. In the case of the C3 stream NetworkStream general, and with him we have to work
    /// Very carefully as a Jedi cutter groin lightsaber.
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    ///<param name="offset"></param>
    ///<returns></returns>
    Task<Stream> GetReadStreamAsync(string domain, string path, long offset);

    Task<Stream> GetReadStreamAsync(string domain, string path, long offset, long length);

    ///<summary>
    /// Saves the contents of the stream in the repository.
    ///</summary>
    /// <param name="domain"> </param>
    /// <param name="path"> </param>
    /// <param name="stream"> flow. Is read from the current position! Desirable to set to 0 when the transmission MemoryStream instance </param>
    /// <param name="token"></param>
    /// <returns> </returns>
    Task<Uri> SaveAsync(string domain, string path, Stream stream, CancellationToken token = default);

    /// <summary>
    /// Saves the contents of the stream in the repository.
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="stream"></param>
    /// <param name="acl"></param>
    /// <param name="token"></param>
    /// <returns></returns>
    Task<Uri> SaveAsync(string domain, string path, Stream stream, ACL acl, CancellationToken token = default);

    /// <summary>
    /// Saves the contents of the stream in the repository.
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="stream"></param>
    /// <param name="attachmentFileName"></param>
    /// <param name="token"></param>
    /// <returns></returns>
    Task<Uri> SaveAsync(string domain, string path, Stream stream, string attachmentFileName, CancellationToken token = default);

    /// <summary>
    /// Saves the contents of the stream in the repository.
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="ownerId"></param>
    /// <param name="stream"></param>
    /// <param name="attachmentFileName"></param>
    /// <param name="allowQuotaGrace"></param>
    /// <param name="token"></param>
    /// <returns></returns>
    Task<Uri> SaveAsync(string domain, string path, Guid ownerId, Stream stream, string attachmentFileName, bool allowQuotaGrace = false, CancellationToken token = default);

    /// <summary>
    /// Saves the contents of the stream in the repository.
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="stream"></param>
    /// <param name="contentType"></param>
    /// <param name="contentDisposition"></param>
    /// <param name="token"></param>
    /// <returns></returns>
    Task<Uri> SaveAsync(string domain, string path, Stream stream, string contentType, string contentDisposition, CancellationToken token = default);

    Task<string> InitiateChunkedUploadAsync(string domain, string path);

    Task<string> UploadChunkAsync(string domain, string path, string uploadId, Stream stream, long defaultChunkSize, int chunkNumber, long chunkLength);

    Task<Uri> FinalizeChunkedUploadAsync(string domain, string path, string uploadId, Dictionary<int, string> eTags);

    Task AbortChunkedUploadAsync(string domain, string path, string uploadId);

    bool IsSupportedPreSignedUri { get; }

    bool IsContentAsAttachment(string domain);

    ///<summary>
    /// Deletes file
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    Task DeleteAsync(string domain, string path);

    ///<summary>
    /// Deletes file by mask
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="folderPath"></param>
    ///<param name="pattern">Wildcard mask (*.png)</param>
    ///<param name="recursive"></param>
    Task DeleteFilesAsync(string domain, string folderPath, string pattern, bool recursive);

    ///<summary>
    /// Deletes files
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="paths"></param>
    Task DeleteFilesAsync(string domain, List<string> paths);

    ///<summary>
    /// Moves file
    ///</summary>
    ///<param name="srcDomain"></param>
    ///<param name="srcPath"></param>
    ///<param name="newDomain"></param>
    ///<param name="newPath"></param>
    ///<param name="quotaCheckFileSize"></param>
    ///<returns></returns>
    Task<Uri> MoveAsync(string srcDomain, string srcPath, string newDomain, string newPath, bool quotaCheckFileSize = true);

    ///<summary>
    /// Moves file
    ///</summary>
    ///<param name="srcdomain"></param>
    ///<param name="srcpath"></param>
    ///<param name="newdomain"></param>
    ///<param name="newpath"></param>
    ///<param name="ownerId"></param>
    ///<param name="quotaCheckFileSize"></param>
    ///<returns></returns>
    Task<Uri> MoveAsync(string srcdomain, string srcpath, string newdomain, string newpath, Guid ownerId, bool quotaCheckFileSize = true);

    /// <summary>
    ///  Returns a list of links to all subfolders
    /// </summary>
    /// <param name="domain"></param>
    /// <param name="path"></param>
    /// <param name="recursive">iterate subdirectories or not</param>
    /// <returns></returns>
    IAsyncEnumerable<string> ListDirectoriesRelativeAsync(string domain, string path, bool recursive);

    ///<summary>
    /// Returns a list of relative paths for all files
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    ///<param name="pattern">Wildcard mask (*. jpg for example)</param>
    ///<param name="recursive">iterate subdirectories or not</param>
    ///<returns></returns>
    IAsyncEnumerable<string> ListFilesRelativeAsync(string domain, string path, string pattern, bool recursive);

    ///<summary>
    /// Checks whether a file exists. On s3 it took long time.
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    ///<returns></returns>

    Task<bool> IsFileAsync(string domain, string path);

    ///<summary>
    /// Checks whether a directory exists. On s3 it took long time.
    ///</summary>
    ///<param name="domain"></param>
    ///<param name="path"></param>
    ///<returns></returns>
    Task<bool> IsDirectoryAsync(string domain, string path);

    Task DeleteDirectoryAsync(string domain, string path);

    Task<long> GetFileSizeAsync(string domain, string path);

    Task<Uri> CopyAsync(string srcDomain, string path, string newDomain, string newPath);

    //Then there are restarted methods without domain. functionally identical to the top

#pragma warning disable 1591
    Task<Stream> GetReadStreamAsync(string path);
    Task<Uri> SaveAsync(string path, Stream stream, CancellationToken token = default);
    Task DeleteAsync(string path);
    Task DeleteFilesAsync(string folderPath, string pattern, bool recursive);
    Task<Uri> MoveAsync(string srcPath, string newDomain, string newPath);
    IAsyncEnumerable<string> ListDirectoriesRelativeAsync(string path, bool recursive);
    Task<bool> IsFileAsync(string path);
    Task<bool> IsDirectoryAsync(string path);
    Task DeleteDirectoryAsync(string path);
    Task DeleteDirectoryAsync(Guid ownerId, string path);

    /// <summary>
    /// Deletes directories, each with the owner its size is counted to, up to <paramref name="maxDegreeOfParallelism"/>
    /// at once, and takes the sizes off the quota with a write for an owner after each group of directories it
    /// deletes, not after each directory. A directory that fails is logged and does not stop the others.
    /// </summary>
    Task DeleteDirectoriesAsync(IEnumerable<KeyValuePair<string, Guid>> directories, int maxDegreeOfParallelism);
    Task<long> GetFileSizeAsync(string path);
    Task<Uri> CopyAsync(string path, string newDomain, string newPath);
#pragma warning restore 1591


    Task<IDataStore> ConfigureAsync(string tenant, Handler handlerConfig, Module moduleConfig, IDictionary<string, string> props, IDataStoreValidator validator);
    IDataStore SetQuotaController(IQuotaController controller);
    Task DeleteExpiredAsync(string domain, string path, TimeSpan oldThreshold);

    Task<string> GetFileEtagAsync(string domain, string path);

    Task<string> GetUrlWithHashAsync(string domain, string path);

    string GetRootDirectory(string domain);
}
