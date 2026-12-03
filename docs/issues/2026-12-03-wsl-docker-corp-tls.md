# 사내 TLS 검사로 WSL Docker 이미지 받기 실패

- 날짜: 2026-12-03
- 대상: WSL Ubuntu의 Docker, RSSHub 이미지(`diygod/rsshub`), Windows 사내 네트워크
- 같은 원인: [2026-11-06-folo-cli-corp-tls.md](2026-11-06-folo-cli-corp-tls.md)
- 상태: 해결했습니다. 이미지를 받아 컨테이너를 띄웠고, 컨테이너 안 RSSHub가 NASA·Hacker News를 정상으로 긁었습니다.

## 증상

```
$ sudo docker pull diygod/rsshub
failed to copy: httpReadSeeker: failed open: failed to do request: Get "https://production.cloudfront.docker.com/...":
tls: failed to verify certificate: x509: certificate signed by unknown authority
```

## 원인

사내 네트워크가 HTTPS를 중간에서 풀어 검사하고, 사내 CA로 다시 서명합니다. 받은 인증서 체인은 다음과 같습니다.

```
0 s:CN=*.cloudfront.docker.com
  i:C=KR, ST=Rep.Korea, L=Seoul, O=Nexon, CN=NEXON
1 s:C=KR, ST=Rep.Korea, L=Seoul, O=Nexon, CN=NEXON  (자체 서명 루트)
```

Windows 인증서 저장소에는 이 루트 CA가 있지만, WSL Ubuntu의 CA 목록에는 없습니다. 그래서 Ubuntu 안의 Docker가 인증서를 거부합니다.

## 조치

1. Windows 저장소에서 사내 루트 CA를 PEM으로 내보냈습니다. 파일은 `C:\Users\jinpyo.kim\nexon-root.crt`이고 2027-11-01까지 유효합니다.

   ```powershell
   $c = Get-ChildItem Cert:\LocalMachine\Root, Cert:\CurrentUser\Root | Where-Object { $_.Subject -like '*CN=NEXON,*' } | Select-Object -First 1
   "-----BEGIN CERTIFICATE-----`n" + [Convert]::ToBase64String($c.RawData, 'InsertLineBreaks') + "`n-----END CERTIFICATE-----" |
     Set-Content -Encoding ascii $HOME\nexon-root.crt
   ```

2. Ubuntu에 넣고 Docker를 다시 시작합니다. `update-ca-certificates` 출력에 `1 added`가 보이면 정상입니다.

   ```bash
   sudo cp /mnt/c/Users/jinpyo.kim/nexon-root.crt /usr/local/share/ca-certificates/
   sudo update-ca-certificates
   sudo service docker restart        # systemd: sudo systemctl restart docker
   sudo docker pull diygod/rsshub
   ```

   Ubuntu 안의 `curl`, `apt`, `git`도 같은 CA 목록을 쓰므로 함께 해결됩니다.

3. 컨테이너 안의 RSSHub(Node)가 사이트를 긁을 때도 같은 검사를 거칩니다. 호스트의 CA 묶음을 넣어 주고 Node가 그것도 믿게 합니다.

   ```bash
   sudo docker run -d --name rsshub --restart unless-stopped -p 1200:1200 \
     -v /etc/ssl/certs/ca-certificates.crt:/etc/ssl/certs/ca-certificates.crt:ro \
     -e NODE_EXTRA_CA_CERTS=/etc/ssl/certs/ca-certificates.crt \
     diygod/rsshub
   ```

## 함께 확인한 것

- Windows의 `C:\docker\docker.exe`는 Windows 컨테이너 전용 엔진(`OSType: windows`)이라 Linux 이미지인 RSSHub를 돌릴 수 없습니다. WSL Ubuntu의 Docker를 씁니다.
- WSL 계정이 `docker` 그룹에 없으면 `permission denied ... docker.sock`이 납니다. `sudo`를 붙이거나 `sudo usermod -aG docker $USER` 후 `wsl --terminate Ubuntu`로 다시 시작합니다.

## 교훈

사내 CA는 Windows 저장소에만 들어 있습니다. WSL, Docker 컨테이너, Node처럼 자기 CA 목록을 쓰는 환경은 하나씩 따로 믿게 해야 합니다. 검증을 끄는 방법(`--insecure`, `NODE_TLS_REJECT_UNAUTHORIZED=0`)은 쓰지 않습니다.
