import { useState } from "react";
import { Button, Dialog, TextField } from "@/core/ui";
import { MAX_TITLE_CHARS } from "../paths";
import { strings } from "../strings";

type Props = {
  title: string;
  pending: boolean;
  error?: string;
  onSave: (title: string) => void;
  onClose: () => void;
};

export function RenameDialog({
  title,
  pending,
  error,
  onSave,
  onClose,
}: Props) {
  const t = strings.conversation;
  const [value, setValue] = useState(title);
  const clean = value.trim();
  return (
    <Dialog title={t.renameTitle} onClose={onClose}>
      <form
        className="flex flex-col gap-4"
        onSubmit={(event) => {
          event.preventDefault();
          if (clean && !pending) onSave(clean);
        }}
      >
        <TextField
          label={t.renameLabel}
          value={value}
          maxLength={MAX_TITLE_CHARS}
          hint={t.renameHint(MAX_TITLE_CHARS)}
          error={error}
          onChange={(event) => setValue(event.target.value)}
        />
        <div className="flex flex-wrap justify-end gap-3">
          <Button variant="secondary" onClick={onClose}>
            {t.cancel}
          </Button>
          <Button
            type="submit"
            disabled={!clean}
            loading={pending}
            loadingLabel={t.renameSaving}
          >
            {t.renameSave}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
