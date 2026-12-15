(() => {
    "use strict";

    function initializeImagePreview() {
        const input = document.getElementById("ImageUrl");
        const preview = document.getElementById("productImagePreview");

        if (!input || !preview) return;

        function showMessage(message) {
            preview.replaceChildren();
            preview.classList.add("is-empty");
            preview.textContent = message;
        }

        function updatePreview() {
            const value = input.value.trim();

            if (!value) {
                showMessage("Paste an image URL to preview");
                return;
            }

            let parsedUrl;
            try {
                parsedUrl = new URL(value, window.location.origin);
            } catch {
                showMessage("Enter a valid image URL");
                return;
            }

            if (!["http:", "https:"].includes(parsedUrl.protocol)) {
                showMessage("Use an HTTP or HTTPS image URL");
                return;
            }

            const image = new Image();
            image.alt = "Product image preview";
            image.onload = function () {
                preview.classList.remove("is-empty");
                preview.replaceChildren(image);
            };
            image.onerror = function () {
                showMessage("Image could not be loaded. Check the URL.");
            };
            image.src = parsedUrl.href;
        }

        input.addEventListener("input", updatePreview);
        updatePreview();
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", initializeImagePreview);
    } else {
        initializeImagePreview();
    }
})();