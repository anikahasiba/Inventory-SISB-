// SmartStock responsive navigation and layout interactions.
(() => {
    "use strict";

    const body = document.body;
    const sidebar = document.getElementById("appSidebar");
    const collapseButton = document.getElementById("sidebarCollapse");
    const mobileButton = document.getElementById("mobileMenuToggle");
    const backdrop = document.querySelector("[data-sidebar-close]");
    const storageKey = "smartstock.sidebar.collapsed";

    if (!sidebar) return;

    const isMobile = () => window.matchMedia("(max-width: 820px)").matches;

    const closeMobileNav = () => {
        body.classList.remove("mobile-nav-open");
        mobileButton?.setAttribute("aria-expanded", "false");
        mobileButton?.setAttribute("aria-label", "Open navigation");
    };

    mobileButton?.addEventListener("click", () => {
        const open = body.classList.toggle("mobile-nav-open");
        mobileButton.setAttribute("aria-expanded", String(open));
        mobileButton.setAttribute("aria-label", open ? "Close navigation" : "Open navigation");
    });

    backdrop?.addEventListener("click", closeMobileNav);

    sidebar.querySelectorAll(".nav-link-item").forEach(link => {
        link.addEventListener("click", () => {
            if (isMobile()) closeMobileNav();
        });
    });

    collapseButton?.addEventListener("click", () => {
        if (isMobile()) return;
        const collapsed = body.classList.toggle("sidebar-collapsed");
        try {
            window.localStorage.setItem(storageKey, String(collapsed));
        } catch {
            // Storage may be unavailable; the control still works for this page view.
        }
        collapseButton.setAttribute("aria-label", collapsed ? "Expand navigation" : "Collapse navigation");
        collapseButton.setAttribute("title", collapsed ? "Expand navigation" : "Collapse navigation");
    });

    try {
        if (!isMobile() && window.localStorage.getItem(storageKey) === "true") {
            body.classList.add("sidebar-collapsed");
            collapseButton?.setAttribute("aria-label", "Expand navigation");
            collapseButton?.setAttribute("title", "Expand navigation");
        }
    } catch {
        // Ignore storage restrictions and use the expanded default.
    }

    window.addEventListener("resize", () => {
        if (!isMobile()) closeMobileNav();
    });

    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && body.classList.contains("mobile-nav-open")) {
            closeMobileNav();
            mobileButton?.focus();
        }
    });
})();
