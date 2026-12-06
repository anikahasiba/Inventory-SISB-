(() => {
    "use strict";

    const L = [
        "0001101", "0011001", "0010011", "0111101", "0100011",
        "0110001", "0101111", "0111011", "0110111", "0001011"
    ];
    const G = [
        "0100111", "0110011", "0011011", "0100001", "0011101",
        "0111001", "0000101", "0010001", "0001001", "0010111"
    ];
    const R = [
        "1110010", "1100110", "1101100", "1000010", "1011100",
        "1001110", "1010000", "1000100", "1001000", "1110100"
    ];
    const PARITY = [
        "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG",
        "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"
    ];

    function renderBarcode(svg) {
        const value = (svg.getAttribute("data-ean13") || "").trim();

        if (!/^\\d{13}$/.test(value)) {
            svg.setAttribute("aria-label", "Barcode unavailable: expected 13 digits");
            return;
        }

        const digits = value.split("").map(Number);
        const parity = PARITY[digits[0]];
        let bits = "101";

        for (let i = 1; i <= 6; i++) {
            bits += (parity[i - 1] === "L" ? L : G)[digits[i]];
        }

        bits += "01010";

        for (let i = 7; i <= 12; i++) {
            bits += R[digits[i]];
        }

        bits += "101";

        if (bits.length !== 95) {
            return;
        }

        const ns = "http://www.w3.org/2000/svg";
        svg.replaceChildren();
        svg.setAttribute("viewBox", "0 0 95 55");
        svg.setAttribute("width", "190");
        svg.setAttribute("height", "110");
        svg.setAttribute("role", "img");
        svg.setAttribute("aria-label", "EAN-13 barcode " + value);

        for (let i = 0; i < bits.length; i++) {
            if (bits[i] !== "1") continue;

            const bar = document.createElementNS(ns, "rect");
            bar.setAttribute("x", String(i));
            bar.setAttribute("y", "0");
            bar.setAttribute("width", "1");
            bar.setAttribute("height", "46");
            bar.setAttribute("fill", "#111827");
            svg.appendChild(bar);
        }

        const label = document.createElementNS(ns, "text");
        label.setAttribute("x", "47.5");
        label.setAttribute("y", "54");
        label.setAttribute("text-anchor", "middle");
        label.setAttribute("font-family", "monospace");
        label.setAttribute("font-size", "7");
        label.setAttribute("fill", "#111827");
        label.textContent = value;
        svg.appendChild(label);
    }

    function initialize() {
        document.querySelectorAll("svg[data-ean13]").forEach(renderBarcode);
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", initialize);
    } else {
        initialize();
    }
})();