import type { ComponentProps, ReactNode } from "react";
import { ZHToggleTile } from "../ZHToggleTile";
import "./collection.css";

export function ZHCollectionMethods({ children }: { children: ReactNode }) {
  return <div className="zh-collection-methods">{children}</div>;
}

/** Consumer composes capture and supplementary content for each method. */
export function ZHCollectionMethod({ children, ...tileProps }:
  ComponentProps<typeof ZHToggleTile> & { children?: ReactNode }) {
  return <div className="zh-collection-method"><ZHToggleTile {...tileProps} />{children}</div>;
}
