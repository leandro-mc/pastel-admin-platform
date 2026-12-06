/** «1 productor», «3 productores». */
export const plural = (count: number, one: string, many: string) =>
  `${count} ${count === 1 ? one : many}`;
