import { useNavigate } from "react-router";
import { useNotify } from "@/core/notifications";
import { cosechaPaths } from "../paths";
import { strings } from "../strings";
import { pageClass } from "../styles";
import { OrderForm } from "./orders/OrderForm";
import { PageHeader } from "../components/PageHeader";
import { Panel } from "../components/Panel";

const t = strings.orders;

/** Alta de un pedido (`/pedidos/nuevo`). */
export function Component() {
  const navigate = useNavigate();
  const notify = useNotify();
  return (
    <section data-module="cosecha" className={pageClass}>
      <PageHeader title={t.newTitle} />
      <Panel>
        <OrderForm
          onDone={(created) => {
            notify(t.form.created);
            void navigate(cosechaPaths.order(created.summary.id));
          }}
          onCancel={() => void navigate(cosechaPaths.orders)}
        />
      </Panel>
    </section>
  );
}
