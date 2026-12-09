# curl

In Git Bash `curl` is the real curl. In Windows PowerShell 5.1, `curl` is an alias for
`Invoke-WebRequest`; use `curl.exe` there.

## Requests

- `curl https://api.example.com/items` — Simple GET, body to stdout.
- `curl -s https://api.example.com/items | python -m json.tool` — Silent GET, pretty-printed JSON.
- `curl -sS https://api.example.com/items` — Silent but still show errors.
- `curl "https://api.example.com/search?q=a%20b&limit=5"` — Quote URLs that contain `&` or `?`.
- `curl -G --data-urlencode "q=a b" https://api.example.com/search` — Build an encoded query string.
- `curl -X POST -H "Content-Type: application/json" -d '{"name":"x"}' https://api.example.com/items` — POST JSON.
- `curl --json '{"name":"x"}' https://api.example.com/items` — POST JSON shortcut (curl 7.82+; sets Content-Type and Accept).
- `curl -X POST -H "Content-Type: application/json" -d @body.json https://api.example.com/items` — POST JSON from a file.
- `curl -X PUT -d '{"done":true}' -H "Content-Type: application/json" https://api.example.com/items/1` — PUT.
- `curl -X DELETE https://api.example.com/items/1` — DELETE.
- `curl -d "user=a&pass=b" https://example.com/login` — POST form-urlencoded.
- [PowerShell] `curl.exe -X POST -H "Content-Type: application/json" -d '{\"name\":\"x\"}' https://api.example.com/items` — PowerShell 5.1 strips inner quotes when calling native programs, so escape them.

## Headers & auth

- `curl -H "Authorization: Bearer $TOKEN" https://api.example.com/me` — Bearer token from a shell variable.
- `curl -u user:pass https://example.com` — Basic auth.
- `curl -H "Accept: application/json" -H "X-Api-Key: $KEY" https://api.example.com` — Several custom headers.
- `curl -A "Mozilla/5.0" https://example.com` — Custom User-Agent.
- `curl -b cookies.txt -c cookies.txt https://example.com` — Send and save cookies.

## Inspecting responses

- `curl -i https://example.com` — Response headers plus body.
- `curl -I https://example.com` — Headers only (HEAD request).
- `curl -v https://example.com` — Verbose: request headers, TLS handshake, response headers.
- `curl -s -o /dev/null -w "%{http_code} %{time_total}s\n" https://example.com` — Just status code and total time.
- `curl -L https://example.com` — Follow redirects.
- `curl -sIL https://bit.ly/x | grep -i location` — See every redirect hop.
- `curl -k https://localhost:8443` — Skip TLS verification (local self-signed certs only).
- `curl --resolve example.com:443:127.0.0.1 https://example.com` — Force a hostname to an IP (test before DNS changes).
- `curl --max-time 10 --retry 3 https://example.com` — Timeout and retries.

## Downloads & uploads

- `curl -O https://example.com/file.zip` — Download, keeping the remote file name.
- `curl -o out.zip https://example.com/file.zip` — Download to a chosen name.
- `curl -LO https://github.com/user/repo/releases/download/v1/tool.zip` — Download through redirects (GitHub releases).
- `curl -C - -O https://example.com/big.iso` — Resume an interrupted download.
- `curl -F "file=@photo.jpg" https://example.com/upload` — Multipart form upload of a file.
- `curl -F "file=@photo.jpg;type=image/jpeg" -F "title=Hello" https://example.com/upload` — File plus text fields, explicit MIME type.
- `curl -T file.txt https://example.com/upload/file.txt` — PUT-upload a raw file.
