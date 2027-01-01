for (const button of document.querySelectorAll('.sql button')) {
  const code = button.closest('.sql').querySelector('code');
  let timer;

  button.hidden = false;
  button.addEventListener('click', async () => {
    let copied = true;
    try {
      await navigator.clipboard.writeText(code.textContent);
    } catch {
      // Some browsers do not allow this for a file on disk. Try the old way. If that fails too, the text stays selected.
      getSelection().selectAllChildren(code);
      copied = document.execCommand('copy');
    }

    button.textContent = copied ? 'Copied' : 'Selected';
    clearTimeout(timer);
    timer = setTimeout(() => { button.textContent = 'Copy'; }, 2000);
  });
}
