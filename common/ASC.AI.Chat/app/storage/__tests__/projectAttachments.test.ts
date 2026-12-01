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
// source code, which remains licensed under the GNU AGPL version 3.
//
// SPDX-License-Identifier: AGPL-3.0-only

import { beforeEach, describe, expect, it, vi } from "vitest";

vi.mock("../docspaceFilesApi.js", () => {
  class DocspaceApiHttpError extends Error {
    constructor(public readonly status: number) {
      super(`DocSpace API ${status}`);
    }
  }
  return {
    DocspaceApiHttpError,
    filesApiGet: vi.fn(),
    filesApiRequest: vi.fn(),
    resolveAiProjectEntityId: vi.fn(),
    envelopeResponse: (raw: { response: unknown }) => raw.response,
  };
});
vi.mock("../docspaceFileTransfer.js", () => ({ mediaTypeOf: () => "application/docx" }));
vi.mock("../roomSkills.js", () => {
  class FileTooLargeError extends Error {}
  return { FileTooLargeError, readFileBytes: vi.fn() };
});

const { DocspaceApiHttpError, filesApiGet, filesApiRequest, resolveAiProjectEntityId } =
  await import("../docspaceFilesApi.js");
const { FileTooLargeError, readFileBytes } = await import("../roomSkills.js");
const {
  copyIntoProject,
  copyManyIntoProject,
  MAX_CONCURRENT_COPIES,
  MAX_COPY_BYTES,
  removeUnsentFromProject,
  uploadInChunks,
} = await import("../projectAttachments.js");

const request = vi.mocked(filesApiRequest);

/** The portal: its settings, the file's description, and the upload session. */
function portal(file: Record<string, unknown>, chunkUploadSize = 4): void {
  vi.mocked(filesApiGet).mockImplementation(async (path) =>
    path === "settings" ? { chunkUploadSize } : file,
  );
  request.mockImplementation(async (_method, path) =>
    path.endsWith("/session")
      ? { response: { id: "s1" } }
      : { response: { file: { id: 77, title: "Report.docx" } } },
  );
}

beforeEach(() => {
  vi.mocked(filesApiGet).mockReset();
  vi.mocked(readFileBytes)
    .mockReset()
    .mockResolvedValue(new Uint8Array([1, 2, 3, 4, 5, 6]));
  request.mockReset();
});

describe("uploadInChunks", () => {
  it("opens a session in the folder and sends the chunks in order", async () => {
    portal({});
    const id = await uploadInChunks(
      "12",
      "Report.docx",
      new Uint8Array([1, 2, 3, 4, 5, 6]),
      "application/docx",
    );
    expect(id).toBe("77");
    const [session, first, second] = request.mock.calls;
    expect(session?.slice(0, 2)).toEqual(["POST", "12/session"]);
    expect(session?.[2]).toEqual({
      json: { fileName: "Report.docx", fileSize: 6, relativePath: "", createNewIfExist: true },
    });
    expect(first?.slice(0, 2)).toEqual(["POST", "12/session/s1"]);
    const chunkSizeOf = (body: unknown): number =>
      ((body as { form: FormData }).form.get("file") as Blob).size;
    expect(chunkSizeOf(first?.[2])).toBe(4);
    expect(chunkSizeOf(second?.[2])).toBe(2);
    expect(request).toHaveBeenCalledTimes(3);
  });
});

describe("copyIntoProject", () => {
  it("copies a file of the portal into the project room and answers the copy", async () => {
    portal({ title: "Report.docx", folderId: 5, pureContentLength: 6 });
    expect(await copyIntoProject("12", "40")).toBe("77");
    expect(readFileBytes).toHaveBeenCalledWith("40", MAX_COPY_BYTES);
  });

  it("leaves a file that already lies in the project room", async () => {
    portal({ title: "Report.docx", folderId: 12 });
    expect(await copyIntoProject("12", "40")).toBe("40");
    expect(request).not.toHaveBeenCalled();
  });

  it("leaves a third-party file and a file over the limit", async () => {
    portal({ title: "Big.docx", folderId: 5, pureContentLength: MAX_COPY_BYTES + 1 });
    expect(await copyIntoProject("12", "sbox-1-abc")).toBe("sbox-1-abc");
    expect(await copyIntoProject("12", "40")).toBe("40");
    expect(readFileBytes).not.toHaveBeenCalled();
  });

  it("attaches the file where it is when the room refuses it or it grows over the limit", async () => {
    portal({ title: "Movie.mp4", folderId: 5 });
    request.mockRejectedValue(new DocspaceApiHttpError(400, "Bad Request", "u"));
    expect(await copyIntoProject("12", "40")).toBe("40");

    vi.mocked(readFileBytes).mockRejectedValue(new FileTooLargeError("40", MAX_COPY_BYTES));
    expect(await copyIntoProject("12", "40")).toBe("40");
  });

  it("attaches the file where it is on any other failure: a timeout, a session without an id", async () => {
    portal({ title: "Report.docx", folderId: 5 });
    vi.mocked(readFileBytes).mockRejectedValue(new DOMException("timed out", "TimeoutError"));
    expect(await copyIntoProject("12", "40")).toBe("40");

    vi.mocked(readFileBytes).mockResolvedValue(new Uint8Array([1]));
    request.mockResolvedValue({ response: {} });
    expect(await copyIntoProject("12", "40")).toBe("40");

    vi.mocked(filesApiGet).mockRejectedValue(new TypeError("fetch failed"));
    expect(await copyIntoProject("12", "40")).toBe("40");
  });
});

describe("copyManyIntoProject", () => {
  it("copies a file named more than once a single time", async () => {
    portal({ title: "Report.docx", folderId: 5, pureContentLength: 6 });
    expect(await copyManyIntoProject("12", ["40", "40", "sbox-1-abc", "40"])).toEqual([
      "77",
      "77",
      "sbox-1-abc",
      "77",
    ]);
    expect(readFileBytes).toHaveBeenCalledTimes(1);
  });

  it("holds no more files in memory at once than the limit, across batches", async () => {
    portal({ title: "Report.docx", folderId: 5, pureContentLength: 6 });
    let held = 0;
    let most = 0;
    const release: (() => void)[] = [];
    vi.mocked(readFileBytes).mockImplementation(async () => {
      held += 1;
      most = Math.max(most, held);
      await new Promise<void>((resolve) => release.push(resolve));
      held -= 1;
      return new Uint8Array([1, 2, 3]);
    });

    const ids = ["41", "42", "43", "44", "45", "46", "47"];
    const batches = Promise.all([
      copyManyIntoProject("12", ids.slice(0, 4)),
      copyManyIntoProject("12", ids.slice(4)),
    ]);
    for (let done = 0; done < ids.length; done++) {
      await vi.waitFor(() => expect(release.length).toBeGreaterThan(0));
      release.shift()!();
    }
    expect((await batches).flat()).toHaveLength(ids.length);
    expect(readFileBytes).toHaveBeenCalledTimes(ids.length);
    expect(most).toBe(MAX_CONCURRENT_COPIES);
  });

  it("frees its place when a copy fails", async () => {
    portal({ title: "Report.docx", folderId: 5 });
    vi.mocked(readFileBytes).mockRejectedValue(new Error("boom"));
    expect(await copyManyIntoProject("12", ["41", "42", "43"])).toEqual(["41", "42", "43"]);

    vi.mocked(readFileBytes).mockResolvedValue(new Uint8Array([1]));
    expect(await copyManyIntoProject("12", ["44", "45", "46"])).toEqual(["77", "77", "77"]);
  });
});

describe("removeUnsentFromProject", () => {
  /** Files 11 and 12 lie in the project room 500, file 13 in a thread folder 501. */
  function files(): void {
    vi.mocked(filesApiGet).mockImplementation(async (path) => {
      const folderId = { "file/11": 500, "file/12": 500, "file/13": 501 }[path];
      return folderId === undefined ? {} : { folderId };
    });
    vi.mocked(resolveAiProjectEntityId).mockImplementation(async (id) =>
      id === "500" ? "500" : undefined,
    );
    request.mockResolvedValue({ response: {} });
  }

  beforeEach(() => {
    vi.mocked(resolveAiProjectEntityId).mockReset();
  });

  it("deletes, past the trash, a dropped attachment's file that still lies in the project room", async () => {
    files();
    await removeUnsentFromProject(["11"]);
    expect(request).toHaveBeenCalledTimes(1);
    expect(request).toHaveBeenCalledWith(
      "DELETE",
      "file/11?returnSingleOperation=true",
      { json: { deleteAfter: false, immediately: true } },
    );
  });

  it("leaves a file a sent message keeps in its thread folder, and a file the user attached where it is", async () => {
    files();
    vi.mocked(filesApiGet).mockImplementation(async (path) =>
      path === "file/13" ? { folderId: 501 } : { folderId: 900 },
    );
    await removeUnsentFromProject(["13", "14"]);
    expect(request).not.toHaveBeenCalled();
  });

  it("asks once for a file named twice, and skips an id that is no file of the portal", async () => {
    files();
    await removeUnsentFromProject(["12", "12", "dropbox-abc"]);
    expect(request).toHaveBeenCalledTimes(1);
    expect(vi.mocked(filesApiGet)).toHaveBeenCalledTimes(1);
  });

  it("leaves the file where it is when the Files API refuses, without failing", async () => {
    files();
    request.mockRejectedValue(new DocspaceApiHttpError(403, "Forbidden", "u"));
    await expect(removeUnsentFromProject(["11"])).resolves.toBeUndefined();
  });
});
