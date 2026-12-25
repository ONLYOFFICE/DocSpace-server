# Tasks

## 1. Server

- [x] 1.1 `aiOpenaiImagesEdits` in the chat service: route, catalogue row, handler, OpenAPI texts, `yarn openapi`
- [x] 1.2 The `metadata` field of the ONLYOFFICE provider
- [x] 1.3 The gateway proxy: the path `images/edits`, the form left unread by MVC, 400 for a `Content-Type` that does not parse
- [x] 1.4 The keep-alive comment only between two events
- [x] 1.5 At most 100 parts in a form
- [x] 1.6 The chat library `1.1.0-release.6.image.7`; `fromConnectedCloud` dropped from a profile write and the document
- [x] 1.7 The images of a Google profile: the translation, its 400 and 422, the OpenAPI texts
- [x] 1.8 The envelope read without parsing its base64; `stream` of the form counts for an envelope
- [x] 1.9 The gateway proxy: the `Content-Type` of the request judged before the key; an answer without a type relayed without one

## 2. Tests

- [x] 2.1 vitest, `openaiPassthrough.test.ts` "images/edits": the envelope, the refused bodies, the limits at and over their value, `metadata`, the answers of the provider
- [x] 2.2 vitest, `openaiPassthrough.stream.test.ts` "image edit streaming": both keep-alives, a failure after each, no comment inside an event
- [x] 2.3 `AiGatewayProxyBodyTests.cs::Proxy_SendsTheBodyAsItCame, Mvc_ActionWithARouteParameter_ReadsTheFormBeforeTheAction, Proxy_ContentTypeThatDoesNotParse_IsRefused, Proxy_RelaysOnlyThePathsOfTheList, Proxy_RelaysTheContentTypeOfTheAnswer_OrNone`
- [x] 2.4 `OpenAiImagesEditsTests.cs::ImagesEdits_ByAUser_ReachesTheProviderAsTheFormItWasSentAs, ImagesEdits_NeitherMultipartNorAnEnvelope_Answers400AndTheProviderIsNotAsked, ImagesEdits_ByAGuest_Answers403AndTheProviderIsNotAsked, GatewayProxy_ContentTypeThatDoesNotParse_Answers400BeforeTheKeyIsAskedFor` on the test stack
- [x] 2.5 vitest, `googleImages.test.ts` and `imageEditEnvelope.test.ts`
- [ ] 2.6 An edit through a real AI gateway: that it serves `images/edits` and reads `metadata` from the form. Not done: the test stack has no gateway. The team of the gateway can answer it

## 3. Specs

- [x] 3.1 `verification.md` of `ai-agents`: the path-list row and rows for `aiOpenaiImagesEdits`
- [x] 3.2 Re-check with `openspec validate --specs --no-interactive` and `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec ai-agents`. The published document does not hold the new operationId `aiOpenaiImagesEdits` yet; it is called over raw HTTP by `OpenAiImagesEditsTests.cs::ImagesEdits_ByAUser_ReachesTheProviderAsTheFormItWasSentAs`
- [ ] 3.3 Regenerate the SDKs. Not part of this branch
