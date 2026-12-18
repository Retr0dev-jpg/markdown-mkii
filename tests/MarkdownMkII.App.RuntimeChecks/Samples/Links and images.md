# Links and images

A README badge: [![build](https://badge.example/build.svg)](https://ci.example/project).

A formula in link text: [$E = mc^2$ on the wiki](https://wiki.example/energy).

A bold link around an image: [**![logo](missing-logo.png) Home**](https://example.com).

A local SVG that does not exist: ![diagram](missing-diagram.svg)

Network images are never loaded: ![share](file://server.example/share/p.png) and ![unc](//server.example/share/p.png).

Images inside the note: ![blue square](data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAIAAACQkWg2AAAAFUlEQVR42mNgqLhCGhrVMKph+GoAAKzFTBDBeSITAAAAAElFTkSuQmCC), ![blue SVG square](data:image/svg+xml,%3Csvg%20xmlns%3D%22http%3A%2F%2Fwww.w3.org%2F2000%2Fsvg%22%20width%3D%2216%22%20height%3D%2216%22%3E%3Crect%20width%3D%2216%22%20height%3D%2216%22%20fill%3D%22%230078d4%22%2F%3E%3C%2Fsvg%3E) and one that holds text: ![plain text](data:text/plain;base64,aGVsbG8=).

A network link: [report](file://server.example/share/report.md), a footnote reference[^1] and [an anchor](#links-and-images).

Superscript and subscript: E = mc^2^ and H~2~O.

> A quote with a [link](https://example.com) and a task:
>
> - [ ] quoted task

[^1]: The footnote.
