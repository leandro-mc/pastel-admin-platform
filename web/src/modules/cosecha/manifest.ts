import {
  BarChart3,
  ClipboardList,
  LayoutDashboard,
  Package,
  Settings,
  Store,
  Target,
  Truck,
  Users,
  Wallet,
} from "lucide-react";
import type { ModuleManifest } from "@/core/modules/types";
import { CosechaIcon } from "./components/CosechaIcon";
import logoLight from "./assets/cosecha-logo.svg";
import logoDark from "./assets/cosecha-logo-dark.svg";
import { cosechaPermissions } from "./paths";
import { strings } from "./strings";

const p = cosechaPermissions;

export default {
  code: "cosecha",
  name: strings.name,
  tagline: strings.tagline,
  icon: CosechaIcon,
  logo: { light: logoLight, dark: logoDark },
  order: 40,
  basePath: "/cosecha",
  access: "permission",
  requiredPermission: p.access,
  nav: [
    {
      label: strings.today.title,
      to: "",
      icon: LayoutDashboard,
      requiredPermission: p.shipmentsRead,
    },
    {
      label: strings.market.title,
      to: "mercado",
      icon: Target,
      requiredPermission: p.marketRead,
    },
    {
      label: strings.shipments.title,
      to: "envios",
      icon: Truck,
      requiredPermission: p.shipmentsRead,
      group: strings.nav.operation,
    },
    {
      label: strings.orders.title,
      to: "pedidos",
      icon: ClipboardList,
      requiredPermission: p.ordersRead,
      group: strings.nav.operation,
    },
    {
      label: strings.people.buyers.title,
      to: "compradores",
      icon: Store,
      requiredPermission: p.buyersRead,
      group: strings.nav.people,
    },
    {
      label: strings.people.producers.title,
      to: "productores",
      icon: Users,
      requiredPermission: p.producersRead,
      group: strings.nav.people,
    },
    {
      label: strings.settlements.title,
      to: "liquidacion",
      icon: Wallet,
      requiredPermission: p.settlementsRead,
      group: strings.nav.money,
    },
    {
      label: strings.reports.title,
      to: "reportes",
      icon: BarChart3,
      requiredPermission: p.reportsRead,
      group: strings.nav.money,
    },
    {
      label: strings.settings.title,
      to: "configuracion",
      icon: Settings,
      requiredPermission: p.catalogRead,
      group: strings.nav.admin,
    },
    {
      label: strings.orders.mine.title,
      to: "mis-pedidos",
      icon: Package,
      requiredPermission: p.ordersReadOwn,
    },
  ],
  routes: [
    { index: true, lazy: () => import("./pages/HomePage") },
    {
      path: "envios",
      crumb: strings.shipments.title,
      lazy: () => import("./pages/ShipmentsPage"),
    },
    {
      path: "envios/nuevo",
      crumb: strings.shipments.plan.title,
      lazy: () => import("./pages/NewShipmentPage"),
    },
    {
      path: "envios/:id",
      crumb: strings.crumb.shipment,
      lazy: () => import("./pages/ShipmentPage"),
    },
    {
      path: "pedidos",
      crumb: strings.orders.title,
      lazy: () => import("./pages/OrdersPage"),
    },
    {
      path: "pedidos/nuevo",
      crumb: strings.orders.newTitle,
      lazy: () => import("./pages/NewOrderPage"),
    },
    {
      path: "pedidos/:id",
      crumb: strings.crumb.order,
      lazy: () => import("./pages/OrderPage"),
    },
    {
      path: "mis-pedidos",
      crumb: strings.orders.mine.title,
      lazy: () => import("./pages/MyOrdersPage"),
    },
    {
      path: "mis-pedidos/:id",
      crumb: strings.crumb.order,
      lazy: () => import("./pages/MyOrderPage"),
    },
    {
      path: "compradores",
      crumb: strings.people.buyers.title,
      lazy: () => import("./pages/BuyersPage"),
    },
    {
      path: "compradores/nuevo",
      crumb: strings.people.buyers.newTitle,
      lazy: () => import("./pages/BuyerPage"),
    },
    {
      path: "compradores/:id",
      crumb: strings.crumb.buyer,
      lazy: () => import("./pages/BuyerPage"),
    },
    {
      path: "productores",
      crumb: strings.people.producers.title,
      lazy: () => import("./pages/ProducersPage"),
    },
    {
      path: "productores/nuevo",
      crumb: strings.people.producers.newTitle,
      lazy: () => import("./pages/ProducerPage"),
    },
    {
      path: "productores/:id",
      crumb: strings.crumb.producer,
      lazy: () => import("./pages/ProducerPage"),
    },
    {
      path: "liquidacion",
      crumb: strings.settlements.title,
      lazy: () => import("./pages/SettlementPage"),
    },
    {
      path: "liquidacion/:producerId",
      crumb: strings.crumb.statement,
      lazy: () => import("./pages/StatementPage"),
    },
    {
      path: "reportes",
      crumb: strings.reports.title,
      lazy: () => import("./pages/ReportsPage"),
    },
    {
      path: "configuracion",
      crumb: strings.settings.title,
      lazy: () => import("./pages/SettingsPage"),
    },
    {
      path: "mercado",
      crumb: strings.market.title,
      lazy: () => import("./pages/market/DashboardPage"),
    },
    {
      path: "mercado/prospectos",
      crumb: strings.market.tabs.leads,
      lazy: () => import("./pages/market/LeadsPage"),
    },
    {
      path: "mercado/prospectos/nuevo",
      crumb: strings.market.leads.new,
      lazy: () => import("./pages/market/LeadPage"),
    },
    {
      path: "mercado/prospectos/:id",
      crumb: strings.crumb.lead,
      lazy: () => import("./pages/market/LeadPage"),
    },
    {
      path: "mercado/importar",
      crumb: strings.market.leads.import,
      lazy: () => import("./pages/market/ImportPage"),
    },
    {
      path: "mercado/contacto",
      crumb: strings.market.tabs.outreach,
      lazy: () => import("./pages/market/OutreachPage"),
    },
    {
      path: "mercado/muestras",
      crumb: strings.market.tabs.samples,
      lazy: () => import("./pages/market/SamplesPage"),
    },
    {
      path: "mercado/cotizaciones",
      crumb: strings.market.tabs.quotes,
      lazy: () => import("./pages/market/QuotesPage"),
    },
    {
      path: "mercado/cotizaciones/nueva",
      crumb: strings.market.quotes.new,
      lazy: () => import("./pages/market/QuotePage"),
    },
    {
      path: "mercado/cotizaciones/:id",
      crumb: strings.crumb.quote,
      lazy: () => import("./pages/market/QuotePage"),
    },
    {
      path: "mercado/ferias",
      crumb: strings.market.tabs.fairs,
      lazy: () => import("./pages/market/FairsPage"),
    },
    {
      path: "mercado/precios",
      crumb: strings.market.tabs.prices,
      lazy: () => import("./pages/market/PricesPage"),
    },
    {
      path: "mercado/kit",
      crumb: strings.market.tabs.kit,
      lazy: () => import("./pages/market/KitPage"),
    },
    {
      path: "mercado/ruta",
      crumb: strings.market.tabs.route,
      lazy: () => import("./pages/market/RoutePage"),
    },
  ],
  platformRoutes: [
    {
      path: "/cosecha/oferta",
      session: false,
      bare: true,
      lazy: () => import("./pages/public/PublicKitPage"),
    },
    {
      path: "/cosecha/baja",
      session: false,
      bare: true,
      lazy: () => import("./pages/public/UnsubscribePage"),
    },
  ],
} satisfies ModuleManifest;
