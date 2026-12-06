import { Plus } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Button, SelectField, TextField, type SelectOption } from "@/core/ui";
import { FormAlert } from "../../../components/FormAlert";
import { TextArea } from "../../../components/TextArea";
import { strings } from "../../../strings";
import { ghostButton, secondaryButton } from "../../../styles";
import { FormDialog } from "../shared";

export type EditorField<T> = {
  key: keyof T & string;
  label: string;
  area?: boolean;
  options?: SelectOption[];
};

type Props<T> = {
  title: string;
  items: T[];
  fields: EditorField<T>[];
  blank: () => T;
  pending: boolean;
  error: unknown;
  onSave: (items: T[]) => void;
  onClose: () => void;
};

/** Edita una lista de conocimiento (tareas, fuentes o guiones) y la guarda completa. */
export function ListEditor<T extends { id: string; title: string }>({
  title,
  items,
  fields,
  blank,
  pending,
  error,
  onSave,
  onClose,
}: Props<T>) {
  const [list, setList] = useState(items);
  const [open, setOpen] = useState<string>();
  const submit = (event: FormEvent) => {
    event.preventDefault();
    onSave(list);
  };

  return (
    <FormDialog title={title} onClose={onClose} wide>
      <form onSubmit={submit} noValidate className="flex flex-col gap-2">
        {list.map((item, index) => (
          <div key={item.id} className="rounded-lg border border-line p-2">
            <div className="flex items-center justify-between gap-2">
              <button
                type="button"
                aria-expanded={open === item.id}
                onClick={() => setOpen(open === item.id ? undefined : item.id)}
                className="min-w-0 flex-1 text-left text-sm font-medium text-fg"
              >
                {item.title || strings.market.route.untitled}
              </button>
              <button
                type="button"
                onClick={() =>
                  setList((current) => current.filter((_, i) => i !== index))
                }
                className={`${ghostButton} px-2!`}
              >
                {strings.common.remove}
              </button>
            </div>
            {open === item.id ? (
              <div className="flex flex-col gap-2 pt-2">
                {fields.map((field) => {
                  const value = String(item[field.key] ?? "");
                  const change = (event: { target: { value: string } }) =>
                    setList((current) =>
                      current.map((other, i) =>
                        i === index
                          ? {
                              ...other,
                              [field.key]: event.target.value || null,
                            }
                          : other,
                      ),
                    );
                  if (field.options)
                    return (
                      <SelectField
                        key={field.key}
                        label={field.label}
                        value={value}
                        options={field.options}
                        onChange={change}
                      />
                    );
                  return field.area ? (
                    <TextArea
                      key={field.key}
                      label={field.label}
                      value={value}
                      onChange={change}
                      rows={4}
                    />
                  ) : (
                    <TextField
                      key={field.key}
                      label={field.label}
                      value={value}
                      onChange={change}
                    />
                  );
                })}
              </div>
            ) : null}
          </div>
        ))}
        <button
          type="button"
          className={`${secondaryButton} self-start`}
          onClick={() => {
            const next = blank();
            setList((current) => [...current, next]);
            setOpen(next.id);
          }}
        >
          <Plus aria-hidden="true" className="size-4" />
          {strings.common.add}
        </button>
        <FormAlert error={error} />
        <Button
          type="submit"
          className="self-end"
          loading={pending}
          loadingLabel={strings.common.saving}
        >
          {strings.common.save}
        </Button>
      </form>
    </FormDialog>
  );
}
