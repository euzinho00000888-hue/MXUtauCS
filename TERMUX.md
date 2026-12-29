# Compilar o MXUtau pelo Termux (GitHub Actions, repositório público)

O celular só envia o código. Quem compila o APK é o GitHub.

**Repositório público:** qualquer pessoa vê o código. Não coloque nele vozes, músicas, senhas ou chaves.

## 1. Preparar (só uma vez)

    pkg update && pkg upgrade -y
    pkg install -y git gh unzip
    termux-setup-storage

    git config --global user.name "SeuNome"
    git config --global user.email "SEU_USUARIO@users.noreply.github.com"

O e-mail `noreply` evita expor seu e-mail real.

    gh auth login -s workflow

Escolha: GitHub.com, HTTPS, Yes, Login with a web browser. Copie o código e abra o link mostrado.

## 2. Primeiro envio

Baixe o `MXUtauCS.zip` para a pasta Downloads e rode:

    cd ~
    unzip -o ~/storage/downloads/MXUtauCS.zip
    cd ~/MXUtauCS
    ls .github/workflows        # tem que aparecer apk.yml

    git init -b main
    git add .
    git commit -m "MXUtau"
    gh repo create MXUtauCS --public --source=. --push

Se você já criou o repositório como privado:

    gh repo edit --visibility public --accept-visibility-change-consequences

## 3. Acompanhar o build

    gh run watch

Escolha o build na lista. Ele começa sozinho a cada `git push`.
Para iniciar à mão: `gh workflow run APK`

## 4. Baixar e instalar o APK

    rm -rf ~/storage/downloads/MXUtau-apk
    gh run download -n MXUtau-apk -D ~/storage/downloads/MXUtau-apk

Abra a pasta Downloads/MXUtau-apk no gerenciador de arquivos e toque no `.apk`.

## 5. Enviar uma versão nova

Baixe o zip novo (confira se o nome não virou `MXUtauCS (1).zip`) e rode:

    cd ~
    unzip -o ~/storage/downloads/MXUtauCS.zip
    cd ~/MXUtauCS
    git add -A
    git commit -m "atualização"
    git push
    gh run watch

## Se der erro

    gh run view --log-failed

Para salvar o erro num arquivo:

    gh run view --log-failed > ~/storage/downloads/erro.txt

- **"refusing to allow ... workflow":** `gh auth refresh -s workflow`
- **"remote origin already exists":** use só `git push -u origin main`
- **App não instala por cima:** cada build usa uma chave de teste nova. Desinstale a versão anterior. Isso apaga a voz importada, então salve seus projetos antes.
