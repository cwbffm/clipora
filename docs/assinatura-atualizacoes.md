# Assinatura de atualizações

Defina uma chave RSA dedicada de pelo menos 2048 bits e mantenha a chave privada fora do repositório e do ambiente de compilação. Exporte apenas a chave pública no formato XML de .NET (`RSAKeyValue` com `Modulus` e `Exponent`).

Compile com `./build.ps1 -UpdatePublicKey caminho-da-chave-publica.xml`. Esse executável exige a assinatura das próximas atualizações. Builds de transição sem chave incorporada continuam validando o digest publicado no GitHub.

Na máquina de assinatura, calcule o SHA-256 do instalador. Assine os bytes ASCII abaixo, com LF em todas as linhas, SHA-256 e RSA PKCS#1 v1.5. Use o número da versão sem o prefixo `v` e o SHA-256 em minúsculas, sem espaços.

```text
Clipora update v1
1.2.3
<sha256>
```

Publique a assinatura binária no mesmo release com o nome `Clipora-1.2.3-Setup.exe.sig`. A última linha do manifesto termina com LF. Suba e confira ambos os arquivos antes de marcar a release como mais recente. Builds com chave incorporada recusam atualização com assinatura ausente, inválida ou incompatível com o instalador.

## Troca de chave em 22/12/2026

A partir da 1.0.151 vale a chave de `scripts/update-public.xml` (RSA 3072). A chave anterior não estava disponível. A pública antiga ficou em `scripts/update-public-ate-1.0.150.xml`, para conferir instaladores até a 1.0.149 com `-PublicKey`. A privada nova fica no repositório de certificados do usuário (`Cert:\CurrentUser\My`, `CN=Clipora Update Signing 2026`); mantenha um `.pfx` protegido por senha fora do computador.
