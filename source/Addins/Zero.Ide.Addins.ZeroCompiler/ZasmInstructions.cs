// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Zero.Assembly;

namespace Zero.Ide.Addins.ZeroCompiler;

internal sealed record ZasmInstruction(
  string Mnemonic,
  string Category,
  string Summary,
  string? WindowsOperands,
  string LinuxOperands,
  string Example,
  string? LinuxExample = null)
{
  public string Text => Mnemonic.ToLowerInvariant();
}

internal static class ZasmInstructions
{
  private const string ArithmeticFlags = "Updates CF, PF, AF, ZF, SF, and OF.";
  private const string LinuxBinary = "r32, r32 or imm32 · r64, r64 or sign-extended imm32";
  private const string LogicalFlags = "Updates PF, ZF, and SF, clears CF and OF, and leaves AF undefined.";
  private const string RelativeLabel = "label (near rel32)";
  private const string ReturnOperands = "no operands, or an unsigned 16-bit stack cleanup count";
  private const string ShortLabel = "label (short rel8, −128 to +127 bytes)";
  private const string WindowsBinary = "r32, r32 or immediate/address";

  // Use the forms implemented by the Zero encoders. The full x86 instruction set is broader.
  public static IReadOnlyList<ZasmInstruction> All { get; } = Array.AsReadOnly<ZasmInstruction>(
  [
    new(Mnemonic.ADD, "Arithmetic", "Adds the source to the destination. " + ArithmeticFlags,
      WindowsBinary, LinuxBinary, "add eax, 4"),
    new(Mnemonic.AND, "Bitwise", "Stores the bitwise AND of the operands in the destination. " + LogicalFlags,
      WindowsBinary, LinuxBinary, "and eax, 0xFF"),
    new(Mnemonic.CALL, "Procedures", "Pushes the return address and transfers control to a procedure.",
      "label or [absolute pointer location], including an import slot",
      "label, r64, or [memory pointer]", "call print_message"),
    new(Mnemonic.CMP, "Comparison", "Sets flags from destination minus source and discards the result. " + ArithmeticFlags,
      WindowsBinary, LinuxBinary, "cmp eax, 10"),
    new(Mnemonic.DB, "Data", "Emits bytes. Strings are encoded as UTF-8.",
      "integer or quoted string, …", "integer or quoted string, …", "message db 'Hello', 0"),
    new(Mnemonic.DD, "Data", "Emits 32-bit little-endian integers.",
      "integer, …", "integer, …", "total: dd 42"),
    new(Mnemonic.DQ, "Data", "Emits 64-bit little-endian integers.",
      null, "integer, …", "counter: dq 42"),
    new(Mnemonic.DW, "Data", "Emits 16-bit little-endian integers.",
      "integer, …", "integer, …", "counts: dw 10, 20"),
    new(Mnemonic.INT, "Interrupts", "Raises a software interrupt. The operating system determines its behavior.",
      "imm8 (0–255)", "imm8 (0–255)", "int 3"),
    new(Mnemonic.JMP, "Control flow", "Transfers control unconditionally.",
      RelativeLabel, "label, r64, or [memory pointer]", "jmp .done"),
    new(Mnemonic.JNZ, "Conditional branch", "Jumps when the zero flag is clear (ZF = 0).",
      RelativeLabel, RelativeLabel, "jnz .loop"),
    new(Mnemonic.JNZ8, "Conditional branch", "Uses a short jump when the zero flag is clear (ZF = 0).",
      ShortLabel, ShortLabel, "jnz8 .loop"),
    new(Mnemonic.JZ, "Conditional branch", "Jumps when the zero flag is set (ZF = 1).",
      RelativeLabel, RelativeLabel, "jz .done"),
    new(Mnemonic.JZ8, "Conditional branch", "Uses a short jump when the zero flag is set (ZF = 1).",
      ShortLabel, ShortLabel, "jz8 .done"),
    new(Mnemonic.LEA, "Addresses", "Computes an effective address without loading the memory at that address.",
      "r32, [memory]", "r32 or r64, [memory] (supports RIP-relative addressing)", "lea eax, [message]"),
    new(Mnemonic.MOV, "Data movement", "Copies a value to the destination. Leaves flags unchanged.",
      "r32, immediate/address or [memory]",
      "r32/r64, immediate/address or [memory] · matching register pair · [memory], r32/r64",
      "mov eax, 42"),
    new(Mnemonic.NOP, "Miscellaneous", "Advances to the next instruction without changing registers or flags.",
      "no operands", "no operands", "nop"),
    new(Mnemonic.OR, "Bitwise", "Stores the bitwise OR of the operands in the destination. " + LogicalFlags,
      WindowsBinary, LinuxBinary, "or eax, 1"),
    new(Mnemonic.POP, "Stack", "Loads the top stack value into a register and advances the stack pointer.",
      "r32", "r64", "pop eax", "pop rax"),
    new(Mnemonic.PUSH, "Stack", "Moves the stack pointer down and stores a value on the stack.",
      "r32 or immediate/address", "r64 or sign-extended imm32", "push 42"),
    new(Mnemonic.RET, "Procedures", "Returns to the address on the stack and optionally discards more stack bytes.",
      ReturnOperands, ReturnOperands, "ret"),
    new(Mnemonic.SUB, "Arithmetic", "Subtracts the source from the destination. " + ArithmeticFlags,
      WindowsBinary, LinuxBinary, "sub eax, 4"),
    new(Mnemonic.SYSCALL, "System calls",
      "Invokes a Linux x64 system call. RAX holds the call number and receives the result. " +
      "Arguments use RDI, RSI, RDX, R10, R8, and R9. RCX and R11 are clobbered.",
      null, "no operands", "syscall"),
    new(Mnemonic.TEST, "Comparison", "Sets flags from the bitwise AND of the operands and discards the result. " + LogicalFlags,
      WindowsBinary, LinuxBinary, "test eax, eax"),
    new(Mnemonic.XOR, "Bitwise", "Stores the bitwise exclusive OR of the operands in the destination. " + LogicalFlags,
      WindowsBinary, LinuxBinary, "xor eax, eax"),
  ]);
}
