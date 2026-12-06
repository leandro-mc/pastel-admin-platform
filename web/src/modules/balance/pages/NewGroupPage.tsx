import { useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router";
import { Alert, Button, SelectField, TextField } from "@/core/ui";
import { secondaryButton } from "@/core/ui/styles";
import { isApiError } from "@/core/api";
import { useCreateGroup } from "../api/mutations";
import { useCurrencies } from "../api/queries";
import { cardClass, pageClass, titleClass } from "../components/styles";
import { fieldError, messageFor } from "../lib/errors";
import { DEFAULT_ZONE, timeZones, todayLocal } from "../lib/timeZones";
import { usePageIdentity } from "../lib/usePageIdentity";
import { strings } from "../strings";

export function Component() {
  usePageIdentity(strings.newGroup.title);
  const navigate = useNavigate();
  const currencies = useCurrencies();
  const create = useCreateGroup();
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [currencyCode, setCurrencyCode] = useState("CRC");
  const [timeZone, setTimeZone] = useState(DEFAULT_ZONE);
  const [startDate, setStartDate] = useState(todayLocal());
  const [nameError, setNameError] = useState<string | undefined>();

  function submit(event: FormEvent) {
    event.preventDefault();
    if (name.trim() === "") {
      setNameError(strings.newGroup.nameRequired);
      return;
    }
    setNameError(undefined);
    create.mutate(
      {
        name: name.trim(),
        description: description.trim(),
        currencyCode,
        startDate,
        timeZone,
      },
      {
        onSuccess: (created) =>
          void navigate(`/balance/grupos/${created.id}/personas`),
      },
    );
  }

  const general =
    create.error && !(isApiError(create.error) && create.error.isValidation);

  return (
    <div className={`${pageClass} max-w-2xl!`}>
      <header>
        <h1 className={titleClass}>{strings.newGroup.title}</h1>
        <p className="text-xs text-muted">{strings.newGroup.description}</p>
      </header>
      <form
        onSubmit={submit}
        noValidate
        className={`${cardClass} grid gap-3 sm:grid-cols-2`}
      >
        {general ? (
          <Alert
            variant="error"
            message={messageFor(create.error)}
            className="sm:col-span-2"
          />
        ) : null}
        <div className="sm:col-span-2">
          <TextField
            label={strings.newGroup.name}
            value={name}
            onChange={(event) => setName(event.target.value)}
            maxLength={200}
            // eslint-disable-next-line jsx-a11y/no-autofocus -- la pantalla existe solo para este campo y se llega a ella por una acción explícita
            autoFocus
            error={nameError ?? fieldError(create.error, "name")}
          />
        </div>
        <div className="sm:col-span-2">
          <TextField
            label={strings.newGroup.descriptionLabel}
            value={description}
            onChange={(event) => setDescription(event.target.value)}
            maxLength={500}
            error={fieldError(create.error, "description")}
          />
        </div>
        <SelectField
          label={strings.newGroup.currency}
          hint={strings.newGroup.currencyHint}
          value={currencyCode}
          onChange={(event) => setCurrencyCode(event.target.value)}
          error={fieldError(create.error, "currencyCode")}
          options={(
            currencies.data ?? [
              {
                code: "CRC",
                name: "Colón costarricense",
                symbol: "₡",
                decimals: 2,
                featured: true,
              },
            ]
          ).map((c) => ({
            value: c.code,
            label: `${c.code} · ${c.name} (${c.symbol})`,
          }))}
        />
        <TextField
          label={strings.newGroup.startDate}
          type="date"
          value={startDate}
          onChange={(event) => setStartDate(event.target.value)}
          error={fieldError(create.error, "startDate")}
        />
        <div className="sm:col-span-2">
          <SelectField
            label={strings.newGroup.timeZone}
            hint={strings.newGroup.timeZoneHint}
            value={timeZone}
            onChange={(event) => setTimeZone(event.target.value)}
            error={fieldError(create.error, "timeZone")}
            options={timeZones().map((zone) => ({
              value: zone,
              label: zone.replace(/_/g, " "),
            }))}
          />
        </div>
        <div className="flex flex-wrap justify-end gap-2 sm:col-span-2">
          <Link to="/balance" className={secondaryButton}>
            {strings.common.cancel}
          </Link>
          <Button
            type="submit"
            loading={create.isPending}
            loadingLabel={strings.common.saving}
          >
            {strings.newGroup.submit}
          </Button>
        </div>
      </form>
    </div>
  );
}
