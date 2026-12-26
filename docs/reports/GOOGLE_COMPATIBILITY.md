# Google Search compatibility

Google served the basic homepage to the pinned WinCairo engine's default Windows identification, but returned the modern markup when the same Windows/WebKit string included Safari's compatibility token and Scarfari's own product token. Adding only a Scarfari token, changing URL parameters, or using a Safari version number without the compatibility token did not work.

Scarfari applies the extra token during main-frame GET navigation only to HTTPS www.google.com on its default port, with no URL credentials, on / or /search. The WebKit navigation policy re-evaluates redirects and restores the default before consuming the main response so page HTML and JavaScript see the regular identifier. The browser engine, TLS checks, cookie policy, and Google accounts behavior did not change. The WinCairo port's default AppleWebKit version token is not the date of the bundled source build.

Verified in the Windows preview using the signed-out public homepage and a public results page. Both had modern search fields and the results page had result headings. Both rendered pages reported the default browser identity from JavaScript. The loopback test verified the expected actual request headers for the temporary compatible navigation, cross-origin image, iframe and both sides of an out-of-scope redirect. URL unit cases excluded insecure HTTP, custom ports, URL credentials, login, the challenge path, redirect paths and lookalike hosts. No account sign-in or challenge was exercised. WebKit's public API uses a page-level override during provisional loading; future engine upgrades should rerun these scope checks.

To repeat: build with Run.ps1 and run the build output with --search-check followed by an absolute report file path. The isolated test uses loopback and two public Google requests.

- Pinned upstream policy re-applies the destination UA on redirects: https://github.com/WebKit/WebKit/blob/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Source/WebCore/loader/DocumentLoader.cpp#L752-L775
- Pinned Windows UA: https://github.com/WebKit/WebKit/blob/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Source/WebCore/platform/win/UserAgentWin.cpp
