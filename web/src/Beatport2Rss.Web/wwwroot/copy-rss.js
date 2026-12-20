document.addEventListener("click", async (event) => {
    const button = event.target.closest("button[data-copy-rss]");
    if (!button) {
        return;
    }

    const input = document.getElementById("rss-url");
    const status = document.getElementById("rss-copy-status");
    try {
        if (navigator.clipboard?.writeText) {
            await navigator.clipboard.writeText(input.value);
        } else {
            input.focus();
            input.select();
            if (!document.execCommand("copy")) {
                throw new Error("Clipboard copy unavailable.");
            }

            button.focus();
        }

        status.textContent = button.dataset.copySuccess;
    } catch {
        status.textContent = button.dataset.copyFailure;
    }
});
