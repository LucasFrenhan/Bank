#!/usr/bin/env sh
# Gera a AC e o certificado de desenvolvimento da bandeira (specs/025-bandeira-externa, R10).
# Usa o openssl de uma imagem de contêiner: nada para instalar na máquina.
#
#   ./scripts/gerar-certificados-bandeira.sh [--force]
#
# Saída em docker/certs/bandeira/ (fora do Git): ac.crt, ac.key, bandeira.crt e bandeira.key.
# O certificado do servidor vale 1 ano, com SAN DNS:bandeira e DNS:localhost, assinado pela AC.
set -eu

raiz=$(cd "$(dirname "$0")/.." && pwd)
destino="$raiz/docker/certs/bandeira"
forcar=0
[ "${1:-}" = "--force" ] && forcar=1

if [ -f "$destino/bandeira.crt" ] && [ "$forcar" -eq 0 ]; then
  echo "Certificados já existem em $destino (use --force para gerar de novo)."
  exit 0
fi

mkdir -p "$destino"
rm -f "$destino"/ac.* "$destino"/bandeira.*

docker run --rm -v "$destino:/certs" -w /certs --entrypoint sh alpine/openssl:3.5.4 -c '
  set -e
  openssl req -x509 -newkey rsa:3072 -nodes -days 730 -sha256 \
    -subj "/CN=Bank Dev - AC da bandeira" \
    -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -keyout ac.key -out ac.crt
  openssl req -newkey rsa:2048 -nodes -sha256 -subj "/CN=bandeira" \
    -keyout bandeira.key -out bandeira.csr
  printf "basicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=DNS:bandeira,DNS:localhost\n" > ext.cnf
  openssl x509 -req -in bandeira.csr -CA ac.crt -CAkey ac.key -CAcreateserial -days 365 -sha256 \
    -extfile ext.cnf -out bandeira.crt
  rm -f bandeira.csr ext.cnf ac.srl
  chmod 644 ac.crt bandeira.crt bandeira.key
  chmod 600 ac.key
'

echo "Certificados gerados em $destino"
