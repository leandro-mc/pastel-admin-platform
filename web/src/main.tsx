import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router";
import AppProviders from "@/app/AppProviders";
import { keepSingleFavicon } from "@/app/favicon";
import { router } from "@/app/router";
import { installGlobalErrorHandlers } from "@/core/log";
import "./core/design/tailwind.css";

installGlobalErrorHandlers();
keepSingleFavicon();

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <AppProviders>
      <RouterProvider router={router} />
    </AppProviders>
  </StrictMode>,
);
