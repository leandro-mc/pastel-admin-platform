import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useReducer, useRef } from "react";
import { api } from "@/core/api";
import { parseChatEvent, type ChatEvent } from "../api/events";
import { asistenteKeys } from "../api/keys";
import { createConversation, streamPath, undoToolCall } from "../api/mutations";
import { fetchConversation } from "../api/queries";
import type { ConversationDetail } from "../api/schemas";
import { readSse } from "../api/sse";
import { strings } from "../strings";
import { initialChatState, chatReducer } from "./chatReducer";
import { toChatError } from "./errors";
import { isTool } from "./chatMessages";

/** Un turno puede encadenar hasta 12 pasos con herramientas y proveedores lentos: el tope del cliente es holgado. */
const STREAM_TIMEOUT_MS = 10 * 60_000;

type Options = {
  /** `null` mientras la conversación no existe: se crea al enviar el primer mensaje. */
  conversationId: string | null;
  scope: string;
  initial?: ConversationDetail;
  onCreated?: (id: string) => void;
};

type ToolInfo = { module: string; scope: string };

/**
 * Estado y acciones de una conversación: enviar un mensaje, decidir una confirmación, detener y deshacer. Cada envío abre un
 * `POST` que responde `text/event-stream`; los eventos entran al reductor (`chatReducer`) y, al terminar, se invalidan las
 * consultas (lista de conversaciones y las apps que el turno modificó) y se sincroniza con el servidor.
 */
export function useChatStream({
  conversationId,
  scope,
  initial,
  onCreated,
}: Options) {
  const client = useQueryClient();
  const [state, dispatch] = useReducer(chatReducer, initial, (detail) =>
    initialChatState(
      detail && {
        messages: detail.messages,
        title: detail.title,
        pendingActions: detail.pendingActions,
      },
    ),
  );
  const id = useRef(conversationId);
  const controller = useRef<AbortController | null>(null);
  const busy = useRef(false);
  const alive = useRef(true);
  const created = useRef(onCreated);
  const tools = useRef(new Map<string, ToolInfo>());
  const touched = useRef(new Set<string>());

  const indexMessages = useCallback(
    (messages: ConversationDetail["messages"]) => {
      for (const message of messages)
        for (const part of message.parts)
          if (isTool(part))
            tools.current.set(part.toolCallId, {
              module: part.module,
              scope: part.scope,
            });
    },
    [],
  );

  useEffect(() => {
    created.current = onCreated;
  }, [onCreated]);

  useEffect(() => {
    alive.current = true;
    if (initial) indexMessages(initial.messages);
    return () => {
      alive.current = false;
      controller.current?.abort();
    };
    // El estado inicial se toma una sola vez: la sesión se reinicia con `key`.
  }, []);

  /** Recuerda qué apps modificó el turno para refrescar sus consultas al terminar. */
  const track = useCallback((event: ChatEvent) => {
    if (event.type === "tool_call" || event.type === "confirmation_required")
      tools.current.set(event.toolCallId, {
        module: event.module,
        scope: event.scope,
      });
    if (event.type === "tool_result" && event.outcome === "ok") {
      const tool = tools.current.get(event.toolCallId);
      if (tool && tool.scope !== "read") touched.current.add(tool.module);
    }
  }, []);

  const settle = useCallback(
    async (aborted: boolean) => {
      void client.invalidateQueries({ queryKey: asistenteKeys.lists });
      for (const module of touched.current)
        void client.invalidateQueries({ queryKey: [module] });
      touched.current.clear();
      if (!id.current || aborted || !alive.current) return;
      try {
        const detail = await client.fetchQuery({
          queryKey: asistenteKeys.conversation(id.current),
          queryFn: ({ signal }) => fetchConversation(id.current!, signal),
          staleTime: 0,
        });
        if (!alive.current) return;
        indexMessages(detail.messages);
        dispatch({
          type: "hydrate",
          messages: detail.messages,
          title: detail.title,
          pendingActions: detail.pendingActions,
        });
      } catch {
        // Sin red para sincronizar, se queda lo que ya se vio; la próxima apertura lo trae del servidor.
      }
    },
    [client, indexMessages],
  );

  /** Abre el flujo, reparte sus eventos y sincroniza al final. Devuelve si el servidor aceptó la petición. */
  const run = useCallback(
    async (
      open: (signal: AbortSignal) => Promise<Response>,
      options: { dropUnsent?: boolean; actionId?: string } = {},
    ): Promise<boolean> => {
      busy.current = true;
      const own = new AbortController();
      controller.current = own;
      let opened = false;
      let finished = false;
      try {
        const response = await open(own.signal);
        opened = true;
        if (!response.body) throw new Error("La respuesta no trae flujo.");
        for await (const raw of readSse(response.body)) {
          const event = parseChatEvent(raw);
          if (!event) continue;
          track(event);
          if (event.type === "done") finished = true;
          if (alive.current) dispatch({ type: "event", event });
        }
        if (!finished && alive.current)
          dispatch({
            type: "fail",
            error: {
              code: "client.interrupted",
              message: strings.errors.interrupted,
            },
          });
      } catch (error) {
        if (!alive.current) return opened;
        if (own.signal.aborted) dispatch({ type: "stop" });
        else {
          const failure = toChatError(error);
          dispatch({
            type: "fail",
            error: failure,
            dropUnsent: !opened && options.dropUnsent,
            expiredAction:
              failure.code === "asistente.action.expired"
                ? options.actionId
                : undefined,
          });
        }
      } finally {
        if (controller.current === own) controller.current = null;
        busy.current = false;
        await settle(own.signal.aborted);
      }
      return opened;
    },
    [settle, track],
  );

  const send = useCallback(
    async (text: string): Promise<boolean> => {
      if (busy.current || !text.trim()) return false;
      busy.current = true;
      dispatch({ type: "send", text });
      return run(
        async (signal) => {
          if (!id.current) {
            const conversation = await createConversation(scope, signal);
            id.current = conversation.id;
            created.current?.(conversation.id);
          }
          return api.stream(
            streamPath.message(id.current),
            { text },
            {
              signal,
              timeoutMs: STREAM_TIMEOUT_MS,
            },
          );
        },
        { dropUnsent: true },
      );
    },
    [run, scope],
  );

  const decide = useCallback(
    async (actionId: string, decision: "approve" | "reject") => {
      if (busy.current || !id.current) return false;
      busy.current = true;
      dispatch({ type: "decide", actionId, decision });
      return run(
        (signal) =>
          api.stream(
            streamPath.decision(id.current!, actionId),
            { decision },
            { signal, timeoutMs: STREAM_TIMEOUT_MS },
          ),
        { actionId },
      );
    },
    [run],
  );

  const stop = useCallback(() => controller.current?.abort(), []);

  const undo = useCallback(
    async (toolCallId: string) => {
      if (!id.current) return;
      dispatch({ type: "undo", toolCallId, state: "working" });
      try {
        const result = await undoToolCall(id.current, toolCallId);
        const failed = ["error", "denied"].includes(
          result.outcome.toLowerCase(),
        );
        dispatch({
          type: "undo",
          toolCallId,
          state: failed ? "failed" : "done",
          text:
            result.text ||
            (failed ? strings.tool.undoFailed : strings.tool.undone),
        });
        const tool = tools.current.get(toolCallId);
        if (tool && !failed)
          void client.invalidateQueries({ queryKey: [tool.module] });
      } catch (error) {
        dispatch({
          type: "undo",
          toolCallId,
          state: "failed",
          text: toChatError(error).message,
        });
      }
    },
    [client],
  );

  const setTitle = useCallback(
    (title: string) =>
      dispatch({ type: "event", event: { type: "title", title } }),
    [],
  );

  return { state, send, decide, stop, undo, setTitle };
}
