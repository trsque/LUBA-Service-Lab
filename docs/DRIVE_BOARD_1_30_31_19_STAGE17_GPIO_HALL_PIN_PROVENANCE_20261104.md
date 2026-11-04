# LUBA 1.30.31.19 — Stage 17: GPIO pin provenance for TIM3 Hall interface

Date: 2026-11-04. Goal: identify physical Hall A/B/C input pins behind the previously verified TIM3 XOR/CC1 capture code, without guessing a motor pinout or health status.

## Prior original-firmware evidence (Stage 10)

- TIM3 peripheral 0x40000400, initialized around 0x0802BECC; timer handle SRAM 0x24000554.
- At 0x08028E54 the firmware sets CR2.TI1S = 1, XORing TIM3_CH1/CH2/CH3 onto TI1.
- TIM3 IRQ at 0x0802D684 handles CC1; 0x0802987A reads TIM3_CCR1 (+0x34).
- Physical motor/channel assignment and any remote getter for independent Hall A/B/C remain unproved.

A three-input XOR capture timestamp cannot identify which physical Hall line failed. Per-line input snapshots or external measurement are necessary; any one GPIO IDR snapshot measures logic level, not an edge count.

## New tooling

tools/research/motor_tim3_gpio_provenance.py:

- Validates the original Motor ATOJ 3.0.0.175 SHA256 by default (expected c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813).
- Disassembles Thumb PC-relative GPIOA..K literals (GPIOA base 0x58020000, 0x400-byte port stride).
- Traces in one straight-line basic block accesses to GPIOx_MODER (+0x00), GPIOx_AFRL (+0x20), GPIOx_AFRH (+0x24), GPIOx_IDR (+0x10), and other GPIO registers.
- Also inventories direct BL/BLX callsites passed a proven GPIO port base in r0. Those are potential calls into configuration routines, NOT confirmed HAL_GPIO_Init.
- Outputs original machine bytes, instruction addresses, register address, access type, and conservative known constant values.
- Never controls a robot, sends CAN data, or modifies firmware.

tools/research/test_motor_tim3_gpio_provenance.py verifies GPIOA_AFRL writing, GPIOC_IDR reading, GPIOB argument passed in a Thumb BL call, strict SHA gate and wrong ATOJ header using **synthetic-only** MCU bytes.

Both original and extended synthetic test runs succeeded in GitHub Actions.

## Determining Hall pin identity

For each candidate port/pin number n the firmware should show:
1. Real MCU family/package, and a manufacturer pin alternate-function table linking the chosen pin to TIM3_CH1, CH2, or CH3.
2. GPIOx_MODER pin bits (MODER >> (2*n)) & 3 = 2 (alternate-function mode).
3. Appropriate GPIOx_AFRL or AFRH nibble (AFR >> (4*(n%8))) & 15 = 2 for an STM32H723 pin using TIM3 AF2, subject to exact chip confirmation.
4. Correlation of the GPIO configuration function with the TIM3 Hall initializer and runtime use.
5. For per-sensor health checking, a verified read-only path for individual input states plus timestamps and known commanded motion; snapshot IDR states alone are insufficient.

STM32H723 datasheet DS13313 identifies various AF2 TIM3 pin assignments, but a datasheet pin possibility is **not** evidence Mammotion routed that pin on the motor board.

## Reproducibility

Install capstone 5 and run the scanner on the actual user motor OTA. The report is written by default to motor_tim3_gpio_candidates.json. Synthetic tests are run with python tools/research/test_motor_tim3_gpio_provenance.py.

**Important execution limitation:** local binary inspection in this stage did not run: container service was unavailable, and the original user OTA is not present in the GitHub repository. Thus no real new GPIO pin assignments, Hall statuses or AF2 settings have been asserted. GitHub Actions verified only the scanner algorithm on synthetic inputs.

Next: inspect authentic scan output; identify the HAL GPIO init call chain and AF2 pin choices, then look for individual GPIO IDR reads in the actual motor firmware. Hardware mapping and live sensor states remain unproven. EXE unchanged.
